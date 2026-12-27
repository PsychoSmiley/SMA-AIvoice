import {introductionForModel} from "./initiative.mjs"
import {StoryGuide} from "./story.mjs"
// The studio owns money, observations and offer history. Live owns the dialogue.
const briefs=[
  ["lookLeft","turn your head a little to your left","close"],
  ["lookRight","turn your head a little to your right","close"],
  ["peace","a playful V beside your cheek","left"],
  ["stepLeft","one step to your own left","wide"],
  ["removeShoes","slip off your shoes for a relaxed portrait","wide"],
  ["sitOnGround","sit on the floor for me","right"],
  ["wave","a candid wave to the lens","close"],
  ["stand","stand up for a full-length frame","wide"],
  ["turnLeft","turn your body a little to the left","right"],
  ["lookUp","lift your chin a little","left"],
  ["handWaist","rest a hand on your waist","right"],
  ["stepRight","one step to your own right","wide"],
  ["openPalm","hold an open palm beside your cheek","right"],
  ["putOnShoes","put the shoes back on for a footwear shot","wide"],
  ["turnRight","turn your shoulders to the right","left"],
  ["lookDown","look down for a moment","close"]
]
// Optional concepts have a fictional fee. Everyday directions have none.
const features=[
  ["kneel","kneel and give me your most defiant look","wide",165],
  ["forwardBend","a dramatic forward bend toward the lens for the cover","right",180]
]
const family=k=>k?.match(/^(look|step|turn)/)?.[0]??k
const shutter=/(?:^|[.!?…,—–-]\s*)(?:that['’]s the shot|that is the shot|that['’]s a keeper|got the shot|i['’]m keeping that one|that['’]s the one|c['’]est dans la boîte|prise validée)(?=$|[.!?…,—– ])/i
const bold=/^(?:(?:let's|lets|can we|i want|how about|please|give me) )?(?:(?:do|try|make it|go for) )?(?:something |a little |a bit )?(?:more )?(?:spicy|spicier|bolder|daring|flirtier|exotic|hotter|sensual|audacieux|osé)(?: please)?$/
const bargain=/^(?:no |no but |only if )?(?:convince me|make me an offer|make it worth (?:my while|it)|not for free|you pay me|how much|what's in it for me|combien|pas gratuitement)$/
const normalized=s=>s.toLowerCase().replace(/’/g,"'").replace(/[.,!…?\s]+/g," ").trim()
const yes=/^(?:(?:yes|sure|ok(?:ay)?|fine|yeah|yep|absolutely|go ahead|go for it|do it|let's do it|deal|all right|alright|sounds good|oui|vas-y|d'accord|ça marche|bien sûr|allons-y)(?:[ ,]+(?:please|i can(?: do that)?|do it|sure|go ahead|let's do it|of course|i will|sounds good|s'il te plaît))?|i can do that)$/
const no=/^(no|no thanks|no thank you|nope|not that|skip|something else|pass|next|i don't want to|non|autre chose|passe|suivant)$/
const poseTests={sitOnGround:/sitground|sentada/i,stand:/^dePieRigida$/,kneel:/kneel|rodilla/i,layOnGround:/layground|acostada/i,forwardBend:/forwardbend/i,doggyA:/doggy/i}
const held=(state,key)=>key==="removeShoes"?!state.shoes:key==="putOnShoes"?state.shoes:
  key==="removeTop"?!state.top:key==="putOnTop"?state.top:poseTests[key]?.test(state.pose)
function canOffer(s,key){
  if(!s.actions.includes(key)||held(s,key))return false
  if(key==="lookRight"&&s.yaw>=32||key==="lookLeft"&&s.yaw<=-32||key==="lookUp"&&s.pitch<=-16)return false
  if(s.hand?.gesture===key)return false
  return true
}
function snapshot(s){return {position:s.position,heading:s.heading,pose:s.pose,yaw:s.yaw,pitch:s.pitch,shoes:s.shoes,hand:s.hand?.gesture}}
export function observed(key,s,base){
  if(!s||!base)return false
  if(held(s,key))return true
  if(key==="handWaist")return s.secondary?.some(name=>/Vientre/i.test(name))??false
  if(key.startsWith("mark_"))return !s.movementLocked&&!!s.position&&!!base.position&&Math.hypot(s.position[0]-base.position[0],s.position[1]-base.position[1])>.35
  if(key==="lookLeft")return s.yaw<base.yaw-10
  if(key==="lookRight")return s.yaw>base.yaw+10
  if(key==="lookUp")return s.pitch<base.pitch-7
  if(key==="lookDown")return s.pitch>base.pitch+7
  if(key.startsWith("step")||key==="approach"){
    if(!base.position||!s.position)return false
    const x=s.position[0]-base.position[0],z=s.position[1]-base.position[1],a=base.heading*Math.PI/180
    const side=x*Math.cos(a)-z*Math.sin(a),front=x*Math.sin(a)+z*Math.cos(a)
    return ({stepLeft:-side,stepRight:side,stepForward:front,stepBack:-front,approach:Math.hypot(x,z)})[key]>.16
  }
  if(key.startsWith("turn")){
    const angle=(s.heading-base.heading+540)%360-180
    return key==="turnLeft"?angle< -12:key==="turnRight"?angle>12:Math.abs(angle)>110
  }
  return s.hand?.gesture===key&&s.hand.framed&&(key!=="peace"||s.hand.shape)
}

export function introduction(s,offer){
  if(s.story)return s.line?"Follow the active conversation. Wait for your own line.":"As the interviewee, introduce yourself naturally and wait for the interviewer to speak."
  if(s.lead)return introductionForModel(s,offer)
  if(s.guided){
    const first=offer?.request??"a portrait facing the lens"
    return "Speak first in English. Introduce yourself as Alex, "+s.name+"'s photographer. Give one warm, playful direction in your own words: "+first+". Wait for their response. No price or payment talk."
  }
  return "Begin immediately in English as "+s.name+". Greet the photographer warmly, say what kind of picture you want today, and suggest two actual options, for example stepping closer or a change of pose. Let them choose naturally."
}
export class Shoot {
  constructor(c){
    this.guide=new StoryGuide()
    this.c=c;this.used=new Set();this.declined=new Set();this.earnings=0;this.completed=0
    this.history=[];this.frame=0;this.due=0;this.lens="close";this.status="ready";this.revision=0;this.paused=false
    if(c.scene().guided)this.offerNext(false)
  }
  get brief(){
    const o=this.offer
    return o?{action:o.key,request:o.text,...(o.fee?{fee:o.fee}:{})}:null
  }
  get display(){return {fee:this.earnings,takes:this.completed,offer:this.brief,status:this.status}}
  tell(text,id=null,speak=true){this.c.append(text,id,speak?"commentary":"thinking")}
  suggest({key,text},id,spoken=false){
    const s=this.c.scene()
    if(!s.guided||!s.actions.includes(key))return
    this.paused=false;this.special=null;this.status="offered";this.since=Date.now();this.reminded=false
    this.spoken="";this.offer={key,text,base:snapshot(s),fee:0};this.used.add(key);this.revision++;this.due=0
    this.c.trace?.note("Current proposal",{key,text,spoken})
    if(!spoken)this.tell("Their idea replaces the previous setup. Ask only whether they want to "+text+". No price. Wait for the answer.",id)
  }
  reconcile(){
    if(!this.offer||this.status!=="offered")return
    const text=this.spoken?.toLowerCase().replace(/’/g,"'")||""
    if(!text||/\b(?:or|don't|not|instead of)\b/.test(text))return
    if(!/\b(?:stand|go|walk|move|step|turn|rest|place|put|hold|sit|wave|come|pose)\b/.test(text)||/\b(?:i will|i'll|i am|i'm|maybe|if|could have|background)\b/.test(text))return
    const spot=/\bwall\b/.test(text)?"wall":/\bdesk\b/.test(text)?"desk":null
    const s=this.c.scene()
    const mark=spot&&s.actions.find(k=>k.startsWith("mark_")&&(spot==="wall"?/wall/i.test(k):/desk/i.test(k)&&!/wall/i.test(k)))
    const key=mark||(/hand.{0,30}waist/.test(text)?"handWaist":/stand up|come upright/.test(text)?"stand":
      /sit (?:down|on the floor)/.test(text)?"sitOnGround":/\bwave\b/.test(text)?"wave":null)
    if(!key||key===this.offer.key)return
    if(!s.actions.includes(key))return this.stop()
    this.suggest({key,text:s.choices?.[key]||key},null,true)
  }
  offerNext(say=true,id=null){
    const s=this.c.scene();if(!s?.guided||this.paused)return
    const available=([k,,,fee=0])=>fee<=1000-this.earnings&&!this.declined.has(k)&&canOffer(s,k)
    const special=this.special?features.filter(available):[]
    const regular=briefs.filter(available)
    const choices=special.length?special:regular
    if(!choices.length){
      this.offer=null;this.status="rest";this.due=0;this.paused=true
      if(say)this.tell("Give them room to talk. Wait for a new idea.",id)
      return
    }
    const last=this.history.at(-1)
    let possible=choices.filter(([k])=>!this.used.has(k))
    if(!possible.length){
      possible=choices.filter(([k])=>!this.history.slice(-3).includes(k))
      if(!possible.length)possible=choices
    }
    const varied=possible.filter(([key])=>family(last)!==family(key))
    const pool=varied.length?varied:possible
    const [key,text,lens,fee=0]=!say?pool[0]:pool[Math.floor(Math.random()*pool.length)]
    const style=this.special
    this.special=null;this.used.add(key)
    this.offer={key,fee,text,base:snapshot(s)};this.lens=lens;this.spoken=""
    this.status="offered";this.due=0;this.since=Date.now();this.reminded=false;this.revision++
    if(!say)return
    const cost=fee?"Offer a fictional $"+fee+" bonus for this particular setup once.":"No price. Leave money out of it."
    const tone=style==="bold"?"They asked for more spark. Be playfully direct, with a specific idea. ":
      style==="alternative"?"They passed. Drop the previous idea and offer this different one once. ":
      "Just give the new direction, no appraisal or filler. "
    this.tell(tone+"Invite one action: "+text+". "+cost+" Wait for their choice or movement.",id)
  }
  stop(){
    this.offer=null;this.paused=true;this.special=null;this.due=0;this.status="paused";this.revision++
  }
  quick(raw){
    const t=normalized(raw)
    if(!this.c.scene()?.guided)return null
    if(bold.test(t.replace(/^(?:(?:um|uh|no|well|actually) )+/,"")))return "bold"
    if(["choice","paused","rest"].includes(this.status)&&/^(?:something else|another idea|next|try something else|different pose|resume|keep going)$/.test(t))return "resume"
    if(this.offer&&no.test(t))return /^(no|nope|non)$/.test(t)?"decline":"pass"
    if(this.status==="offered"&&bargain.test(t))return "counter"
    if(["moving","review","taken","waiting"].includes(this.status)&&(yes.test(t)||/^(?:ok(?:ay)? )?like this$/.test(t)))return "ack"
    if(!this.offer||this.status!=="offered")return null
    if(this.offer.key.startsWith("mark_")&&/^(?:beside it|over there|there|by it|right there)$/.test(t))return "agree"
    if(yes.test(t))return "agree"
    const amount=t.match(/^(?:make it|how about|i want|can you do|disons|je veux)?\s*\$?(\d{1,4})(?: dollars?)?$/i)
    if(amount)return Number(amount[1])
    return null
  }
  async handle(intent,id){
    if(intent==="agree"){
      if(!this.offer)return this.tell("That option is unavailable. Leave the pose unchanged.",id)
    }
    if(intent==="ack")return this.tell("They are responding to the current take. Do not repeat the movement.",id,false)
    if(intent==="resume"||intent==="bold"){
      if(this.status==="moving"||this.status==="review")this.c.apply("stop",false,this.c.id).catch(()=>{})
      this.paused=false;this.offer=null;this.special=intent==="bold"?"bold":null
      this.status="ready";this.due=0
      return this.offerNext(true,id)
    }
    const o=this.offer
    const decline=intent==="pass"||intent==="decline"
    if(!o||this.status!=="offered"&&!decline)return this.tell("There is no unanswered offer. Ask what they mean.",id)
    if(decline){
      this.special=intent==="decline"&&!o.fee?"alternative":null
      if(this.status==="moving"||this.status==="review")this.c.apply("stop",false,this.c.id).catch(()=>{})
      this.declined.add(o.key);this.offer=null;this.status="skipped";this.revision++;this.due=Date.now()+3200
      return this.tell("They passed. Acknowledge it lightly. Drop this idea. Another brief follows.",id)
    }
    if(typeof intent==="number"||intent==="counter"){
      const max=Math.min(1000-this.earnings,Math.max(o.fee,220))
      if(max<=o.fee)return this.tell("There is no room to increase this fee. Let them choose whether to pass.",id)
      const wanted=intent==="counter"?(o.fee?o.fee+30:90):intent
      if(wanted===0)return this.tell("No bonus requested. Leave the direction unchanged.",id,false)
      o.fee=Math.max(o.fee,Math.min(wanted,max));this.since=Date.now()
      return this.tell("Your new offer is $"+o.fee+" for "+o.text+". Ask whether that works. Wait for agreement.",id)
    }
    const s=this.c.scene()
    if(observed(o.key,s,o.base)){
      this.status="moving";this.since=Date.now()
      return this.tell("They already moved. Wait for frame confirmation.",id,false)
    }
    if(!canOffer(s,o.key)){
      if(/^(turn|step)/.test(o.key)&&!o.waitUntil){
        o.waitUntil=Date.now()+3500;o.waitEpoch=this.c.generation
        this.status="waiting"
        return this.tell("They are moving. Wait briefly for the turn or step to become available.",id,false)
      }
      this.offer=null;this.status="changed";this.due=Date.now()+2500
      return this.tell("The setup changed. No need to force that pose. Offer a different setup shortly.",id)
    }
    this.status="moving";this.since=Date.now()
    const result=await this.c.apply(o.key,false,this.c.id)
    if(this.offer!==o||!this.c.live()||this.status!=="moving")return
    this.tell("They accepted "+o.text+". Game response: "+result+". Watch the lens. No payment or success claim yet.",id,false)
  }
  // An acknowledgment alone never scores. Require a changed state, framing, a new frame and a hold.
  tick(now){
    const s=this.c.scene()
    if(!s)return
    if(this.guide.update(this.c,s,now))return
    if(!s.guided||s.alex?.action||this.paused||this.status==="wardrobe")return
    if(!this.offer){
      if(this.due&&now>this.due&&now-this.c.last>1100&&now>=(this.c.playingUntil||0))this.offerNext()
      return
    }
    const o=this.offer
    if(this.status==="waiting"){
      if(o.waitEpoch!==this.c.generation||now>=o.waitUntil){
        this.status="offered";this.since=now
        return this.tell("Movement changed. Ask whether they still want this direction. Do not move them automatically.")
      }
      if(canOffer(s,o.key)||observed(o.key,s,o.base)){
        this.status="offered"
        this.handle("agree").catch(()=>this.stop())
      }
      return
    }
    const valid=s.face&&now-this.frame<750&&observed(o.key,s,o.base)
    if(valid){
      o.hold??=now
      if(now-o.hold>=500&&this.frame>=o.hold){
        if(!o.verify){
          o.verify=now;o.words="";this.status="review"
          const phrases=["That’s the one.","I’m keeping that one.","Got the shot.","That’s a keeper.","That’s the shot."]
          const phrase=phrases[this.completed%phrases.length]
          this.tell("The movement is framed and held: "+o.text+". Inspect the newest image. If visually right, say “"+phrase+"” and leave a beat of silence. Otherwise one practical adjustment. No praise or lighting commentary.")
        }
      }
    }else{
      if(o.verify){o.verify=0;o.words="";this.status="moving"}
      o.hold=null
      const opposite={stepLeft:"stepRight",stepRight:"stepLeft"}[o.key]
      if(opposite&&!o.corrected&&now-this.since>2200&&observed(opposite,s,o.base)){
        o.corrected=true
        this.tell("They stepped in the opposite direction. Ask for the other way from where they are now, in their own frame. No shutter cue.")
        o.base=snapshot(s)
      }
    }
    if(o.verify&&now-o.verify>14500){
      this.offer=null;this.status="unconfirmed";this.due=now+3800
      this.tell("That take was not visually confirmed. Don't count or pay it. Reset for a new idea.")
    }else if(!o.verify&&this.status==="moving"&&now-this.since>(o.key.startsWith("mark_")?16500:7000)){
      this.offer=null;this.status="unconfirmed";this.due=now+3500
      this.tell("The motion wasn't confirmed in frame. Acknowledge it and move on without payment.")
    }else if(!o.verify&&!this.reminded&&now-this.since>20000&&now-this.c.last>7500){
      this.reminded=true;this.tell("One brief, low-pressure reminder of the current idea: "+o.text+". Offer to change it, then give them space.")
    }
  }
  clarify(message,id){
    this.stop();this.status="choice"
    this.c.trace?.note("Clarification",message)
    this.tell(message+" The old proposal is closed. No movement, repeated offer or price. Wait for their choice.",id)
  }
  hear(delta){
    const o=this.offer
    if(!o||!delta)return
    this.spoken=((this.spoken||"")+delta).slice(-200)
    o.words=((o.words||"")+delta).slice(-180)
    if(!shutter.test(o.words.trim()))return
    if(!o.verify||this.status!=="review"||o.hold!=null&&(!this.c.scene()?.face||!observed(o.key,this.c.scene(),o.base)||Date.now()-this.frame>=750)){
      o.words=""
      if(!o.early){
        o.early=true
        this.c.trace?.note("Early shutter",o.key)
        this.tell("That was premature. The requested motion has not been verified. Correct yourself briefly and wait for their movement.")
      }
      return
    }
    this.earnings+=o.fee;this.completed++;this.history.push(o.key)
    this.offer=null;this.status="taken";this.due=Date.now()+7800
    this.tell("Take recorded."+(o.fee?" Bonus $"+o.fee+" recorded.":"")+" Do not read a running total. Wait for the next idea.",null,false)
  }
}
