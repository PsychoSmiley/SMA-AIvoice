import {readFileSync} from "node:fs"
import {expression} from "./reaction.mjs"
const prompt=readFileSync(new URL("./director.txt",import.meta.url),"utf8")
const vocabulary=["none","stand","kneel","sitOnGround","layOnGround","forwardBend","lean","doggyA",
  "lookLeft","lookRight","lookUp","lookDown","center","stepLeft","stepRight","stepForward","stepBack","observe","stop","peace","wave","point","fist","relaxHand","pinch","flatPalm","grip","openPalm"]
const schema={type:"object",properties:{action:{type:"string"},followUp:{type:"string"},requireShoes:{type:"boolean"},hint:{type:"string"}},
 required:["action","followUp","requireShoes","hint"],additionalProperties:false}
export function compact(state,text=""){
  const {choices={},localIdentity,spaTurn,...rest}=state
  if(rest.goals?.spa)rest.goals={...rest.goals,spa:{...rest.goals.spa,timerId:undefined}}
  // Give the voice and action planner the same visible cues, without campaign scores.
  if(state.lead){
    const {tone,covering}=expression(state)
    rest.expression={tone,covering}
    delete rest.mood;delete rest.consent;delete rest.secondary;delete rest.directedCover
  }
  const tokens=text.toLowerCase().split(/[^\p{L}\p{N}]+/u).filter(t=>t.length>=3)
  const score=s=>tokens.filter(t=>s.toLowerCase().includes(t)).length
  // The native action IDs already contain the action and body area. Keep every
  // ID, spending the description budget on names the caller actually mentioned.
  const readable=id=>/^(native_|remove|putOn|cover|overShoulder)/.test(id)
  const active=new Set(state.actions)
  const items=Object.entries(choices).filter(([id])=>active.has(id))
  const rank=([id,label])=>score(id+" "+label)*5+(readable(id)?0:1)
  if(!state.line?.waiting)items.sort((a,b)=>rank(b)-rank(a))
  const limit=state.mono?Math.max(800,5200-Buffer.byteLength(JSON.stringify(rest))):4200
  let bytes=0
  const kept=Object.fromEntries(items.filter(([id,label])=>{
    const cost=Buffer.byteLength(JSON.stringify({[id]:label}))+2
    if(bytes+cost>limit)return false
    bytes+=cost;return true
  }))
  return {...rest,choices:kept}
}
export function request(state,history,latest,model="gpt-6.3-astra",effort="low"){
  const data={state:compact(state,latest),history:history.slice(-1200),latest:latest.slice(-650)}
  const body={model,store:false,reasoning:{effort},max_output_tokens:effort==="medium"?850:512,
    prompt_cache_options:{mode:"explicit",ttl:"30m"},prompt_cache_key:"agency-shoot-v2",
    input:[{role:"developer",content:[{type:"input_text",text:prompt,prompt_cache_breakpoint:{mode:"explicit"}}]},
      {role:"user",content:JSON.stringify(data)}],
    text:{verbosity:"low",format:{type:"json_schema",name:"studio_action",strict:true,schema}}}
  // The scene is a JSON string inside the request. Count its actual escaped
  // size, preserving every action ID, the latest utterance and the cache prefix.
  const fit=()=>{body.input[1].content=JSON.stringify(data);return Buffer.byteLength(JSON.stringify(body))<16000}
  if(fit())return body
  const keys=Object.keys(data.state.choices)
  while(keys.length){
    for(const k of keys.splice(-8))delete data.state.choices[k]
    if(fit())return body
  }
  while(data.history){
    data.history=data.history.slice(200)
    if(fit())break
  }
  return body
}
export function review(result,state){
  const fallback={action:"none",hint:"No verified action. Ask for clarification."}
  if(result.status!=="completed")return fallback
  let d
  try{d=JSON.parse(result.value)}catch{return fallback}
  if(typeof d?.action!=="string"||!(vocabulary.includes(d?.action)||Object.hasOwn(state.choices||{},d?.action)||["agree","pass","counter","resume"].includes(d?.action))||typeof d.hint!=="string"||typeof d.requireShoes!=="boolean")return fallback
  if(d.action!=="none" && !state.actions.includes(d.action))return {...fallback,hint:"That action is unavailable."}
  if(d.requireShoes && state.shoes!==true)return {...fallback,hint:"Shoes are not verified. Ask whether the current outfit works."}
  const followUp=d.action!=="none" && d.action!=="stop" && d.followUp!==d.action && state.actions.includes(d.followUp)
    && /^(lookRight|lookLeft|lookUp|lookDown|center|wave|peace|point|stepLeft|stepRight|turnLeft|turnRight|removeShoes|putOnShoes|sitOnGround)$/.test(d.followUp)?d.followUp:"none"
  return {...d,followUp,hint:d.hint.slice(0,240)}
}
export const demoState={id:"demo",name:"Camille",age:28,traits:"playful, confident",mood:"relaxed",pose:"standing",shoes:true,
  clothes:["boots","jacket"],actions:vocabulary.filter(x=>x!=="none")}