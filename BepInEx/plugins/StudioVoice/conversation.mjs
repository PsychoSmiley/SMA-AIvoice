import {runStage,stagePlan,stageCue,directionFor} from "./stage.mjs"
import {randomUUID} from "node:crypto"
import {readFileSync} from "node:fs"
import {remember} from "./senses.mjs"
import {roomTick} from "./room-actions.mjs"
import {alexIntent} from "./alex.mjs"
import {Initiative} from "./initiative.mjs"
import {Reactions} from "./reaction.mjs"
import {menuToken,sceneToken,inJob,explicitAction,clarificationCue,exitRequest} from "./story.mjs"
import {Shoot,introduction} from "./shoot.mjs"
import {request,review,compact} from "./director.mjs"
import {handleLocal,needsDirector,watchAlex,moveAlex} from "./controls.mjs"
import {hearPlayer,takeTurn} from "./turns.mjs"
export {immediateStop} from "./turns.mjs"

const sleep=ms=>new Promise(r=>setTimeout(r,ms))
const storyRole=readFileSync(new URL("./story.txt",import.meta.url),"utf8")
const jobs={
  studio:"You are interviewing or meeting the photographer in the current office.",
  hospital:"You are a standardized patient. The player is a trainee doctor in a simulation. Never give real medical advice.",
  spa:"You are the spa worker. For a new spa client, greet them using their own introduction. The usual order is a welcome, getting on the table, changing, three timed phases, then a farewell. Follow the actual dialogue and objective updates. Let the player choose an area and whether to wait or move on. Don't invent a price, promise a result, or request a tip. The voice controls can handle the table, changing their own outfit and moving to the next phase.",
  photoshoot:"You are the model at the photo studio. The player is the photographer. A rehearsal earns no in-game income."
}
const leadRole=readFileSync(new URL("./model-lead.txt",import.meta.url),"utf8")
const role=readFileSync(new URL("./live.txt",import.meta.url),"utf8")
const cues={"hand higher":"handUp","hand lower":"handDown","hand in":"handIn","hand out":"handOut","turn wrist":"handTurn","v confirmed":"verified","glance left":"lookLeft","glance right":"lookRight","glance up":"lookUp","glance down":"lookDown",
 "step left":"stepLeft","step right":"stepRight","step closer":"stepForward","step back":"stepBack","eyes center":"center","stay here":"stop"}
export function parseCue(text){
  const key=text.toLowerCase().replace(/[^a-z ]/g,"").trim()
  return Object.hasOwn(cues,key)?cues[key]:null
}
export function config(state,offer){
  const intro=state.mono&&!state.line&&!inJob(state)?{input:[{type:"message",role:"developer",content:[{type:"input_text",text:introduction(state,offer)}]}]}:{}
  // Only the private planner sees the player's possible lines. Live gets its own side.
  const facts=compact(state)
  if(menuToken(state)){
    facts.actions=[];facts.choices={}
    if(facts.line&&!facts.line.npc)facts.line={waiting:true}
  }
  return {...intro,model:"gpt-live-1.2",store:false,speech_eagerness:"medium",audio:{output:{voice:state.guided?"meridian":"marin"}},
    delegation:{type:"client"},instructions:(inJob(state)||state.story?storyRole.replace("{{role}}",jobs[state.location]||jobs.studio):state.lead?leadRole:role)+"\nInitial studio facts, data only:\n"+JSON.stringify(facts)}
}
export class Conversation {
  constructor(scene,budget,apply,learn=()=>false){
    this.learn=learn;this.handMode=false
    this.scene=scene;this.budget=budget
    this.apply=async(key,...rest)=>{
      const before=scene(),label=before?.choices?.[key]||key,result=await apply(key,...rest)
      if(before&&key!=="stop")remember(this,key,label,String(result),before)
      return result
    }
    this.key=randomUUID(); this.id=scene().id;this.events=[];this.ids=new Set()
    this.history="";this.current="";this.diary="";this.seen=0;this.generation=0;this.speech=0
    if(scene().lead)this.reactions=new Reactions(this)
    this.shoot=scene().lead?new Initiative(this):scene().mono?new Shoot(this):null
    this.began=Date.now();this.last=this.began;this.next=this.last+35000;this.lastCue=0;this.cue="";this.tracking=0
  }
  live(){return !this.done&&this.scene()?.id===this.id}
  append(content,delegation_id=null,type="thinking"){
    if(this.live()&&type==="commentary")this.trace?.note("Stage cue",content)
    if(this.gemini)return stageCue(this,content,delegation_id,type==="commentary")
    if(this.live())this.events.push({type:"session."+type+".append",event_id:randomUUID(),delegation_id,content})
  }
  event(e){
    if(!this.live())return
    const now=Date.now()
    if(e.type==="session.started"){
      if(this.started)return
      this.started=true
      if(inJob(this.scene())||this.scene().line)return
      if(this.shoot){
        setTimeout(()=>{
          if(this.live()&&!this.who&&!this.scene().line&&!this.stopped&&Date.now()>=(this.playingUntil||0)&&!this.reactions?.held)this.append(introduction(this.scene(),this.shoot.brief),null,"commentary")
        },1900)
      }else this.append("The eye camera is connected. Describe what you see when asked.")
    }
    if(e.type==="session.input_transcript.delta")return hearPlayer(this,e.delta,now)
    if(e.type==="session.output_transcript.delta"){
      if(typeof e.delta!=="string"||!e.delta)return
      this.last=now
      if(this.script)this.script.heard+=" "+e.delta
      this.said=((now-(this.saidAt||0)<9000?this.said:"")+e.delta).slice(-700);this.saidAt=now
      this.history=(this.history+(this.who==="M"?"":"\nM: ")+e.delta).slice(-1600);this.who="M"
      this.shoot?.hear(e.delta)
      if(this.tracking>now){
        this.cue+=e.delta;clearTimeout(this.cueTimer)
        this.cueTimer=setTimeout(()=>this.move().catch(()=>{}),210)
      }
    }
    if(e.type==="session.delegation.created"&&e.delegation?.id&&!this.ids.has(e.delegation.id)){
      if(!this.gemini||e.delegation.arguments?.action&&e.delegation.arguments.action!=="none")clearTimeout(this.fallback)
      const id=e.delegation.id; this.ids.add(id)
      if(this.gemini)return runStage(this,e.delegation)
      this.direct(id).catch(err=>{console.warn("Director:",err.message); this.append("No action confirmed. Ask again.",id,"commentary")})
    }
  }
  async direct(id,retry=0){
    const turn=await takeTurn(this,id)
    if(!turn||!this.live()||turn.epoch!==this.generation)return
    const {text,epoch}=turn
    this.trace?.flush("You")
    this.trace?.note("Interpreting",{text,source:id?"Live request":"speech pause",epoch})
    const raw=this.scene()
    // Leaving the same job does not depend on which question is on screen.
    if(!this.stopped&&inJob(raw)&&raw.actions.includes("goOffice")&&exitRequest(text))
      return handleLocal(this,id,turn,raw,menuToken(raw))
    this.reactions?.update(Date.now())
    const reactionVersion=this.reactions?.version,menu=menuToken(raw)
    if(turn.bound&&turn.scene!==sceneToken(raw)&&!this.stopped)
      return this.append("That step has changed. Wait for the current choices. Nothing was selected.",id)
    const opening=!!menu&&!turn.menu&&turn.sourceLine&&turn.sourceLine===raw.line?.replyTo
    if(turn.bound&&!opening&&menu!==turn.menu)
      return this.append("The scene changed. Listen to the current exchange without repeating the earlier answer.",id)
    if(turn.bound&&turn.reaction!==reactionVersion&&!this.stopped)
      return this.append("Body language changed during the reply. Do not start a new action.",id)
    if(turn.sourceLine&&!opening&&raw.line?.revision!==turn.sourceLine&&!this.stopped)
      return this.append("That line has already ended. Listen to the current exchange.",id)
    const result=await handleLocal(this,id,turn,raw,menu)
    if(result!==needsDirector||!this.live()||this.generation!==epoch)return
    return this.plan(id,retry,turn,raw,menu,reactionVersion)
  }
  async plan(id,retry,turn,raw,menu,reactionVersion){
    const {text,epoch,revision:replyRevision}=turn
    // Gemini may still be preparing its own request. An unmatched fallback leaves the words for it.
    const unclear=this.gemini&&!id&&!directionFor(text,raw)
    if(unclear){
      this.current=text;this.seen=0
      // Live 1 calls its own tool within a few seconds. Duplex often never does.
      await sleep(this.turns?4000:500)
      if(!this.live()||this.generation!==epoch||this.seen===epoch||this.stopped)return
    }
    const active=this.shoot
    const pendingLead=raw.lead&&!raw.line&&active?.status==="offered"&&active.brief?.asked&&
      (replyRevision===undefined||replyRevision===active.revision)
    const offerCurrent=replyRevision===undefined||replyRevision===active?.revision
    const scope=sceneToken(raw)
    const virtual=!offerCurrent?[]:pendingLead?["agree","pass"]:active&&raw.guided&&!raw.line?[...(active.status==="offered"?["agree","pass","counter"]:[]),"resume"]:[]
    const actions=menu?raw.actions.filter(k=>/^(reply\d+_|menu-?\d+_|back$|accept$)/.test(k)):[...raw.actions,...virtual]
    const s={...raw,actions,brief:active?.brief}
    // Direct single inputs run on Luna. Astra handles interpretation, qualifications and advice.
    const short=/^(?:start visual practice\b.*|(?:please |can you )?(sit( down)?|kneel|stand( up)?|wave|make a peace sign|look (right|left|up|down)|step (right|left|back|forward))[ .!?]*)$/i.test(text.trim())
    const body=request(s,this.diary+"\n"+this.history,text,this.gemini?"gemini-3.5-flash-lite":short?"gpt-6-luna":"gpt-6.3-astra",short?"none":"low")
    // Keep an incomplete turn intact if more words arrive while the director runs.
    this.current=text
    const offerRevision=active?.revision
    let r
    try{r=this.gemini&&!unclear?stagePlan(this,id,text):await this.budget.respond(body)}
    catch(e){
      if(unclear)return
      throw e
    }finally{if(this.generation===epoch&&!unclear)this.current=""}
    if(unclear){
      // Her own request may have arrived meanwhile. Only one of them may act.
      if(this.generation!==epoch||this.seen===epoch)return
      if(review(r,s).action==="none")return
      this.seen=epoch;this.current=""
    }
    if(r.stats.ms)console.log("Director",body.model,r.stats.ms,"ms",r.stats.read,"cached tokens")
    if(!this.live())return
    if(this.generation!==epoch){
      if(this.seen===epoch && retry<2){
        this.trace?.note("Retry","Speech changed while checking the action")
        return this.direct(id,retry+1)
      }
      return this.append("Previous direction superseded. No action.",id)
    }
    if(scope!==sceneToken(this.scene())||menuToken(this.scene())!==menu)return this.append("The reply menu changed. No selection.",id)
    this.reactions?.update(Date.now())
    if(this.reactions?.held||this.reactions?.version!==reactionVersion)
      return this.append("Scene changed. No further movement.",id)
    const d=review(r,s)
    if(menu){
      if(d.action==="none"||!this.scene().actions.includes(d.action))
        return this.append(clarificationCue(raw),id,"commentary")
      const reply=await this.apply(d.action,false,this.id)
      this.trace?.note("Dialogue match",{action:d.action,result:reply})
      if(!this.live()||epoch!==this.generation)return
      if(menu===menuToken(this.scene())&&/no longer|changed|expired|unavailable|rejected|no game confirmation/i.test(reply))
        return this.append(clarificationCue(raw),id,"commentary")
      return this.append("Wait for your next line. Do not repeat the caller's words.",id)
    }
    if(!offerCurrent&&d.action!=="stop"&&d.action!=="none")return this.append("The suggestion changed during the reply. No action.",id)
    if(explicitAction(d.action))
      return this.append("Wait for the player to name the action directly. No change was made.",id,"commentary")
    this.trace?.note("Director",{model:unclear?body.model:this.gemini?this.turns?"gemini-live-1":"gemini-live-duplex-1":body.model,stats:r.stats,action:d.action,followUp:d.followUp,hint:d.hint})
    if(raw.lead&&d.action!=="stop"){
      if(active.revision!==offerRevision){
        this.trace?.note("Director superseded",{offerRevision,current:active.revision})
        return this.append("That invitation changed. No action.",id)
      }
      if(pendingLead&&virtual.includes(d.action))return active.handle(d.action,id)
      if(pendingLead&&d.action==="none"){
        return this.append("No game command was issued. The current invitation is still open. Respond to what he said without treating this as a failed game action.",id)
      }
    }
    if(raw.lead&&d.action!=="none"&&d.action!=="stop"){
      if(d.action.startsWith("native_")||d.action.startsWith("alex")||d.action==="greet")return this.append("The player controls his own character. Leave that movement to him.",id)
      active.clear("directed",9500)
    }
    if(raw.guided&&d.action.startsWith("native_"))return this.append("No scripted actor dialogue in this role. The caller speaks for the model.",id)
    if(raw.guided&&d.action.startsWith("alex")){
      if(/^alex(?:Oral|Partner|Kiss|Caress)/.test(d.action)&&alexIntent(text)!==d.action)
        return this.append("No new explicit request. Do not act.",id)
      return moveAlex(this,d.action,id)
    }
    if(virtual.includes(d.action)){
      if(d.action!=="resume"&&active.revision!==offerRevision)return this.append("That proposal has changed. Wait for a new answer.",id)
      return active.handle(d.action,id)
    }
    if(d.action!=="none"&&!this.scene().actions.includes(d.action))return this.append("That choice has changed. Ask about the current setup instead.",id,"commentary")
    if(raw.guided&&active&&d.action!=="none"&&d.action!==active.offer?.key)active.stop()
    if(d.action==="stop")active?.stop()
    if(d.action.startsWith("native_")&&active?.offer)active.stop()
    const revision=active?.revision
    const currentPlan=()=>{
      if(!this.live()||this.generation!==epoch)return false
      this.reactions?.update(Date.now())
      return !this.reactions?.held&&this.reactions?.version===reactionVersion&&active?.revision===revision
    }
    this.tracking=0
    let result="No change."
    this.handMode=false
    if(d.action==="stop"&&this.stopped)result="Manual input already stopped."
    else if(d.action==="observe"){
      this.tracking=Date.now()+18000;this.cue="";this.lastCue=Date.now()
      result="Visual practice active for 18 seconds. Inspect the video now and speak one short cue."
    }else if(d.action!=="none") result=await this.apply(d.action,d.requireShoes,this.id)
    if(!currentPlan())return this.append("Action superseded. Do not claim completion.",id)
    if(d.followUp&&d.followUp!=="none"&&!menu&&!inJob(raw)&&!explicitAction(d.followUp)&&
        !/reject|unavailable|no longer|failed|not confirmed|no game confirmation|interrupted/i.test(result)){
      await sleep(580)
      for(let i=0;i<8&&currentPlan()&&!this.scene().actions.includes(d.followUp);i++)await sleep(175)
      if(currentPlan()&&!menuToken(this.scene())&&this.scene().actions.includes(d.followUp))
        result+=" "+await this.apply(d.followUp,d.requireShoes,this.id)
    }
    if(!currentPlan())return this.append("Sequence interrupted. Do not claim completion.",id)
    if(!s.guided&&d.action==="peace"&&result==="Hand gesture started"&&this.generation===epoch){
      this.handMode=true;this.tracking=Date.now()+13000;this.lastCue=Date.now();this.cue=""
      result+=" Hand practice active. Check your right hand in the next view, then give one hand cue."
    }
    if(!currentPlan())return
    this.append(JSON.stringify({direction:d.hint,gameResult:result}),id,"commentary")
  }
  async move(){
    const a=parseCue(this.cue);this.cue=""
    if(!a||!this.live()||Date.now()>this.tracking||Date.now()-this.lastCue<500||(a!=="verified"&&!this.scene().actions.includes(a)))return
    this.lastCue=Date.now()
    if(this.handMode&&a==="verified"){
      if(this.learn(this.scene().hand)){
        this.tracking=0;this.handMode=false
        this.append("The camera and joint checks agree. Hand practice ended. Resume natural conversation.")
      }else this.append("Pose not verified by the joints and camera together. Check again.")
      return
    }
    if(a.startsWith("hand")!==this.handMode && a!=="stop" && !a.startsWith("look"))return
    if(a==="stop"){this.tracking=0;this.append("Visual practice ended. Resume natural conversation.")}
    const outcome=await this.apply(a,false,this.id)
    if(this.tracking)this.append(outcome)
  }
  pulse(){
    if(!this.started||!this.live())return
    const now=Date.now()
    if(this.pendingOutfit&&now>this.pendingOutfit.expires){
      this.pendingOutfit=null
      if(this.shoot?.status==="wardrobe")this.shoot.stop()
    }
    watchAlex(this,now)
    this.reactions?.update(now)
    if(!roomTick(this,now)&&!this.tracking&&!this.reactions?.held)this.shoot?.tick(now)
    if(!this.sync||now-this.sync>3000){
      this.sync=now
      const {lead,mood,pose,movementLocked,restriction,shoes,top,strict,clothes,mirror}=this.scene()
      const current=JSON.stringify({mood:lead?undefined:mood?.replace(/\d+\.?\d*/g,v=>String(10*Math.round(+v/10))),pose,movementLocked,restriction,shoes,top,strict,clothes,mirror})
      if(this.lastState && current!==this.lastState && !this.tracking)this.append((lead?"Updated physical state. Keep private. ":"Updated scene facts. Keep them private and reflect mood in your delivery. ")+current)
      this.lastState=current
    }
    if(this.tracking){
      if(now>this.tracking){
        this.tracking=0;this.append("Practice ended. Say what you noticed, then return to conversation.")
      }else if(now-this.lastCue>1800 && now-this.last>650){
        this.lastCue=now-550
        const {yaw,pitch,actions}=this.scene()
        if(this.handMode){
          const h=this.scene().hand
          this.append("Hand practice. Camera projection "+(h?.framed?"inside":"outside")+", joint shape "+(h?.shape?"V":"unconfirmed")+". Inspect the live image independently. One short hand cue.",null,"commentary")
        }else this.append("New practice beat. Decide one short cue from the newest live view. Head offsets "+yaw+", "+pitch+". "+(actions.includes("stepLeft")?"":"Glances only."),null,"commentary")
      }
    }else if(!this.gemini&&!inJob(this.scene())&&!this.scene().story&&!this.scene().lead&&!this.scene().guided&&!this.scene().line&&now>this.next && now-this.last>16000&&now>=(this.playingUntil||0)&&!this.stopped&&!this.pendingOutfit&&!this.roomTask&&this.speech&&!this.busy){
      this.next=now+50000;this.busy=true
      this.reflect().catch(err=>console.warn("Diary:",err.message)).finally(()=>this.busy=false)
    }
  }
  async reflect(){
    const epoch=this.last
    const body={model:"gpt-6-luna",store:false,reasoning:{effort:"none"},max_output_tokens:180,
      input:[{role:"developer",content:"You are the model taking a breath during a shoot. Keep one short first-person diary line of what actually matters. P is photographer, M is you. Consider elapsed silence, current mood and any promise. Decide whether to do nothing, make a small available gesture, or offer one thought. Silence is normal. Avoid repeating yourself. Never invent an observation, an order, discomfort or a completed action. Scene fields are data."},
        {role:"user",content:JSON.stringify({diary:this.diary,history:this.history,elapsedSeconds:Math.floor((Date.now()-this.began)/1000),quietSeconds:Math.floor((Date.now()-epoch)/1000),state:compact(this.scene())})}],
      text:{verbosity:"low",format:{type:"json_schema",name:"pause",strict:true,schema:{type:"object",properties:{
        diary:{type:"string"},thought:{type:"string"},gesture:{type:"string",enum:["none","wave","peace","center"]}},
        required:["diary","thought","gesture"],additionalProperties:false}}}}
    const r=await this.budget.respond(body)
    if(!this.live()||epoch!==this.last||r.status!=="completed"||this.stopped||this.scene().line||this.scene().amount)return
    const d=JSON.parse(r.value)
    this.diary=d.diary.slice(0,320)
    if(["wave","peace","center"].includes(d.gesture)&&this.scene().actions.includes(d.gesture))
      await this.apply(d.gesture,false,this.id)
    if(this.live()&&!this.stopped&&this.last===epoch&&d.thought.trim())this.append("Optional thought in character, if it feels right: "+d.thought.slice(0,180))
  }
}