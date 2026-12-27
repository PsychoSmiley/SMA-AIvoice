import {compact} from "./director.mjs"
import {menuToken} from "./story.mjs"

const stage={
  type:"function",name:"stage",
  description:"Read the current scene or attempt one currently offered game action in response to the player's latest speech. Use the exact current ID. Read the returned result before describing a change.",
  parameters:{type:"object",properties:{
    action:{type:"string",description:"One current action ID, or 'none' to check the scene and possible choices."},
    requireShoes:{type:"boolean",description:"True only if the player requires shoes to stay on."}
  },required:["action","requireShoes"]}
}
export function duplexConfig(scene,prompt){
  const first=prompt.input?.[0]?.content?.[0]?.text
  return {voice:scene.guided?"Achird":"Fola",tools:[stage],instructions:prompt.instructions+
    "\nLive stage protocol. Speak first with a brief greeting and one specific invitation. Use a sentence or two per turn. "+
    "Delegate to the stage tool whenever the player asks you to act or replies to an in-game choice. "+
    "Use stage with action none when you need current actions, native dialogue or updated facts. Never read action codes aloud. "+
    "If you need to choose among player replies, use the matching choice only after the player expresses it. "+
    "Tool results describe the actual game state. Confirm only what succeeded and adapt to the most recent response. "+
    "If asked to stop, stop speaking and moving. Do not retry refusals or invent completed actions."+
    (first?"\nOpening suggestion: "+first:"")}
}

// Duplex only accepts tool results mid-session. Coalesce unsolicited state
// changes for the next tool read. Never send OpenAI-only events to Google.
export function stageCue(c,content,id){
  const message=String(content).slice(-1800)
  const task=c.tasks?.get(id)
  if(task)task.note=message
  else c.nextCue=message
}
// Delayed or missing Duplex tool calls must not consume the next utterance.
// Only complete, unambiguous single directions qualify for local matching.
const movement=new Map([
  ["wave","wave"],["wave at me","wave"],["make a peace sign","peace"],["show me a peace sign","peace"],
  ["stand","stand"],["stand up","stand"],["sit","sitOnGround"],["sit down","sitOnGround"],["kneel","kneel"],
  ["look left","lookLeft"],["look right","lookRight"],["look up","lookUp"],["look down","lookDown"],
  ["turn around","turnAround"],["turn left","turnLeft"],["turn right","turnRight"],
  ["cross your arms","crossArms"],["put your hand on your waist","handWaist"],
  ["look over your left shoulder","overShoulderL"],["look over your right shoulder","overShoulderR"],
  ["step left","stepLeft"],["step right","stepRight"],["step back","stepBack"],["step forward","stepForward"]
])
export function simpleDirection(text){
  const words=text.toLowerCase().replace(/[,.!?]/g," ").trim().replace(/\s+/g," ")
    .replace(/^(?:(?:please|can you|could you|would you) )+/,"").replace(/ please$/,"")
  return movement.get(words)
}
export function stagePlan(c,id,text){
  const args=c.tasks?.get(id)?.args
  return {status:"completed",stats:{},value:JSON.stringify({
    action:id===null?simpleDirection(text)??"none":typeof args?.action==="string"?args.action:"none",
    requireShoes:args?.requireShoes===true,hint:"Use only the game's confirmed result."
  })}
}
export async function runStage(c,{id,name,arguments:args}){
  if(name!=="stage"||!id||id.length>256)return
  c.tasks??=new Map()
  if(typeof args==="string"){try{args=JSON.parse(args)}catch{args=null}}
  const task={args}
  c.tasks.set(id,task)
  const reading=!args?.action||args.action==="none"
  try{
    if(!reading)await c.direct(id)
    if(!c.live())return
    const s=c.scene()
    const result={outcome:task.note||(reading?"Scene read only":"No action confirmed"),state:compact(s)}
    if(c.nextCue){result.update=c.nextCue;c.nextCue=null}
    if(menuToken(s))result.reminder="Player choices are private. Do not speak as the player."
    c.events.push({type:"function_result",call_id:id,name,result})
  }catch{
    if(c.live())c.events.push({type:"function_result",call_id:id,name,is_error:true,result:{outcome:"No action confirmed"}})
  }finally{c.tasks.delete(id)}
}
