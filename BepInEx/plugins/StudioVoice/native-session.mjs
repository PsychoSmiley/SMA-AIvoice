import {Conversation,config} from "./conversation.mjs"
import {duplexConfig} from "./stage.mjs"
import {senses} from "./senses.mjs"

let state,call,serial=0,frameAt=0,practice={},lastBrief,strip,stripAt=0
const pending=new Map()
const send=data=>outbound(JSON.stringify(data))
const trace={note:(kind,value)=>send({type:"trace",kind,value}),flush(){}}
function ask(type,data,ms){
  const seq=++serial
  return new Promise((resolve,reject)=>{
    const timer=setTimeout(()=>{
      if(!pending.delete(seq))return
      if(type==="action")resolve("No game confirmation")
      else reject(Error("Request timed out"))
    },ms)
    pending.set(seq,{type,resolve,reject,timer})
    send({type,seq,...data})
  })
}
function settle(seq,result,error){
  const job=pending.get(seq)
  if(!job)return
  clearTimeout(job.timer)
  pending.delete(seq)
  if(error)job.reject(Error(error))
  else job.resolve(result)
}
async function apply(action,shoes,id,amount=0){
  if(!call?.live()||state.id!==id||!state.actions.includes(action)||shoes&&!state.shoes)return "Unavailable"
  if(action==="gameAmount"&&(!state.amount||!Number.isSafeInteger(amount)||amount<state.amount.min||amount>state.amount.max))return "Invalid amount."
  for(const [seq,job] of pending){
    if(job.type!=="action")continue
    if(action!=="stop"&&action!=="resetPose")return "Another movement is pending"
    settle(seq,"Interrupted")
  }
  return ask("action",{action,shoes:!!shoes,id,amount,expires:Date.now()+1800,
    spaTurn:state.spaTurn,amountRevision:state.amount?.revision??0,
    label:state.choices?.[action]||action,...(action==="peace"?{raise:2,pull:2,...practice}:{})},1800)
}
function learn(hand){
  if(!hand?.shape||!hand.framed||Date.now()-frameAt>500)return false
  practice={raise:hand.height,pull:hand.inward,twist:hand.turn}
  send({type:"practice",pose:practice})
  return true
}
function close(){
  if(!call)return
  call.done=true
  clearTimeout(call.fallback)
  clearTimeout(call.cueTimer)
  for(const [seq,job] of pending)settle(seq,"Session ended",job.type==="director"?"Closed":null)
  call=null;state=null;lastBrief=strip=null;frameAt=0
}
function begin(m){
  close()
  if(!m.state||!(m.state.age>=18&&m.state.age<110))return
  state=m.state
  practice=m.practice||{}
  const director={respond:body=>ask("director",{body},24000)}
  call=new Conversation(()=>state,director,apply,learn)
  call.trace=trace
  call.gemini=m.provider==="gemini"
  call.turns=call.gemini&&!!m.turns
  const prompt=config(state,call.shoot?.brief)
  if(!m.video)prompt.instructions+="\nCamera off. Use speech and current game facts only. Never imply that you can see."
  send({type:"connect",config:call.gemini?duplexConfig(state,prompt,m.video,m.turns):prompt})
}
export function dispatch(json){
  const m=JSON.parse(json)
  if(m.type==="start")return begin(m)
  if(!call||m.type==="close")return close()
  if(m.type==="state"){
    if(m.state?.id!==call.id)return close()
    state=m.state
  }
  if(m.type==="result")settle(m.seq,m.result,m.error)
  if(m.type==="event")call.event(m.event)
  if(m.type==="frame"){frameAt=Date.now();if(call.shoot)call.shoot.frame=frameAt}
  if(m.type==="pulse"){
    if(m.playing)call.playingUntil=Date.now()+400
    call.pulse()
    if(call.gemini&&Date.now()-stripAt>600){
      const text=senses(call,state)
      if(text!==strip){strip=text;stripAt=Date.now();send({type:"strip",text})}
    }
    const shot=call.shoot?.display
    const brief=shot?[shot.status,shot.offer?.request,shot.activity,
      shot.takes!=null?shot.takes+" shots":"",shot.fee?"$"+shot.fee+" bonus":""].filter(Boolean).join(" / "):""
    const sig=JSON.stringify([brief,call.shoot?.lens])
    if(lastBrief!==sig){lastBrief=sig;send({type:"brief",brief,lens:call.shoot?.lens})}
  }
  while(call.events.length)send({type:"send",event:call.events.shift()})
}
