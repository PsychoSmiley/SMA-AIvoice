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
export function duplexConfig(scene,prompt,video=true,turns=false){
  const first=prompt.input?.[0]?.content?.[0]?.text
  return {voice:scene.guided?"Achird":"Fola",tools:[stage],instructions:prompt.instructions+
    "\nLive stage protocol. Speak first with a brief greeting and one specific invitation. Use a sentence or two per turn. "+
    "Delegate to the stage tool whenever the player asks you to act or replies to an in-game choice. "+
    "Use stage with action none when you need current actions, native dialogue or updated facts. Never read action codes aloud. "+
    "If you need to choose among player replies, use the matching choice only after the player expresses it. "+
    "Tool results describe the actual game state. Confirm only what succeeded and adapt to the most recent response. "+
    "If asked to stop, stop speaking and moving. Do not retry refusals or invent completed actions. "+
    "Your body follows his requests for a pose, a step or a change of clothes within a second or two, so answer as someone going along with it. "+
    (video?"The dark strip under your view is your own body sense: what you wear, where you are, what you just did. It is always right and newer than your memory. "+
      "Never contradict it, mention it or read it aloud. Say you arrived or took something off only once it shows that. If it says something did not happen, admit it. "+
      "When it shows SAY, that is your next line in the scene. Speak it once, in character, then listen. When it shows NOW, do that in your own words. ":"")+
    (turns?"\nText that starts with [cue] is a private stage direction, never his words. Act on it in character and never read it out. A line in quotes there is yours to say once.":"")+
    (first?"\nOpening suggestion: "+first:"")}
}

// Duplex only accepts tool results mid-session. Coalesce unsolicited state
// changes for the next tool read. Never send OpenAI-only events to Google.
export function stageCue(c,content,id,spoken=false){
  const message=String(content).slice(-1800)
  const task=c.tasks?.get(id)
  if(task)task.note=message
  else if(c.turns&&spoken&&!message.startsWith("{"))c.events.push({type:"session.input_text",text:"[cue] "+message})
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
// The microphone can glue her own sentence in front of a request. Try the last
// sentence alone, unless an earlier one sets a condition.
export function lastSentence(text){
  const parts=text.split(/[.!?…]+/).filter(t=>t.trim())
  return parts.length>1&&!/\b(?:if|when|unless|until|don['’]?t|not|never|no|si|quand|pas)\b/i.test(parts.slice(0,-1).join(" "))?parts.at(-1):null
}
export function simpleDirection(text){
  const last=lastSentence(text)
  return direction(text)??(last?direction(last):undefined)
}
// Places and approach depend on what this room offers. Prefer the plainest mark name.
const lead=/^(?:(?:ok(?:ay)?|now|please|just|hey|so|and|then|come on|can you|could you|would you|will you|you need to|you have to|you must|you should|i want you to|i need you to|i'd like you to|let's|go ahead and) )+/
export function roomDirection(text,s){
  const t=text.toLowerCase().replace(/’/g,"'").replace(/[^\p{L}\p{N}' ]+/gu," ").replace(/\s+/g," ").trim().replace(lead,"").replace(/(?: (?:please|now|for me|again))+$/,"")
  const first=keys=>keys.find(k=>s.actions?.includes(k))
  if(/^(?:come|walk|get|move|step)(?: on)?(?: right)?(?: back)?(?: over)?(?: here| to me| towards? me| this way)$|^come over$|^approach(?: me)?$/.test(t))return first(s.proximity?.distance>1.55?["comeOver","approach"]:["comeClose","approach"])
  if(/^(?:come|get|move|step|walk)(?: a (?:little|bit)| a little bit)? (?:closer|nearer)(?: to me)?$/.test(t))return first(s.proximity?.distance>1.8?["comeOver","approach"]:["comeClose","approach"])
  if(/^(?:go|come|move|walk|step) forwards?$/.test(t))return first(["stepForward"])
  if(/^(?:go|move|walk|step) back(?:wards?)?$/.test(t))return first(["stepBack"])
  const place=t.match(/^(?:go|come|walk|move|head|get|step)(?: back)?(?: over)? (?:to|towards?|near|by|at|next to|in front of) (?:the |your |my |that |this )?(.+)$|^(?:go|walk|move) (?:the )?(desk|platform|camera)$/)
  const name=(place?.[1]||place?.[2])?.replace(/ (?:over there|there)$/,"")
  if(!name)return undefined
  return s.actions?.filter(k=>k.startsWith("mark_")&&k.slice(5).toLowerCase().split("_")[0]===name).sort((a,b)=>a.length-b.length)[0]
}
export function directionFor(text,s){
  const last=lastSentence(text)
  return roomDirection(text,s)??(last?roomDirection(last,s):undefined)??simpleDirection(text)
}
function direction(text){
  const words=text.toLowerCase().replace(/[,.!?]/g," ").trim().replace(/\s+/g," ")
    .replace(/^(?:(?:please|can you|could you|would you) )+/,"").replace(/ please$/,"")
  return movement.get(words)
}
export function stagePlan(c,id,text){
  const args=c.tasks?.get(id)?.args
  return {status:"completed",stats:{},value:JSON.stringify({
    action:id===null?directionFor(text,c.scene())??"none":typeof args?.action==="string"?args.action:"none",
    requireShoes:args?.requireShoes===true,hint:"Use only the game's confirmed result."
  })}
}
export async function runStage(c,{id,name,arguments:args}){
  if(name!=="stage"||!id||id.length>256)return
  c.tasks??=new Map()
  if(typeof args==="string"){try{args=JSON.parse(args)}catch{args=null}}
  c.trace?.note("Tool call",{action:args?.action??"none"})
  const task={args}
  c.tasks.set(id,task)
  const reading=!args?.action||args.action==="none"
  try{
    const before=c.did
    if(!reading)await c.direct(id)
    if(!c.live())return
    const s=c.scene()
    // The local fallback may have acted first. Report that instead of a refusal.
    if(!reading&&before===c.did&&before?.key===args.action&&!before.failed&&Date.now()-before.at<15000)task.note="Already done: "+before.label
    const result={outcome:task.note||(reading?"Scene read only":"No action confirmed"),state:compact(s)}
    if(!reading)c.trace?.note("Tool result",String(result.outcome).slice(0,200))
    if(c.nextCue){result.update=c.nextCue;c.nextCue=null}
    if(menuToken(s))result.reminder="Player choices are private. Do not speak as the player."
    c.events.push({type:"function_result",call_id:id,name,result})
  }catch{
    if(c.live())c.events.push({type:"function_result",call_id:id,name,is_error:true,result:{outcome:"No action confirmed"}})
  }finally{c.tasks.delete(id)}
}
