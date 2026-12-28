import {simpleDirection,directionFor} from "./stage.mjs"
import {walking} from "./senses.mjs"
import {roomIntent} from "./room-actions.mjs"
import {alexIntent,alexTopic,locationIdea} from "./alex.mjs"
import {sceneIntent,menuToken,sceneToken,inJob,exitRequest} from "./story.mjs"
import {clothingIntent,ambiguousClothes,wardrobeTopic} from "./wardrobe.mjs"

const sleep=ms=>new Promise(r=>setTimeout(r,ms))
const needsItem=text=>/\b(?:remove|take off|put (?:on|back)|slip off)(?: (?:my|a|one|one of my))?\s*[.…]*$/i.test(text)
const commands=/\b(?:approach|come closer|step closer|walk|stand|sit|kneel|look|wave|peace|follow|turn|take off|remove|shoes|boots|heels|shirt|pose|reply|hello|hi|hey|cheaper|more money|bonjour|oui|enlève|avance|chaussures|tourne|viens|regarde|stop|what can|show me|caress|kiss|lick|poke|dry hump|hand ?job|massage|touch|cover|over (?:my|your) shoulder|look at|practice|something else|continue please|different idea)\b/i
const request=/\b(?:come|go|move|get|put|take|lose|drop|lie|lay|bend|lean|turn|show|give|try|step|walk|run|sit|stand|kneel|look|raise|lower|open|close|cross|spread|hold|keep|bring|follow|remove|wear|closer|back|forwards?|still|didn't|haven't)\b/i
const practice=/^(?:(?:please|hey|can you|could you|would you)[, ]+)*(?:start visual practice|track |follow |make a peace sign|give me a peace sign|sit down|stand up|take a step|look (?:left|right|up|down)|kneel|wave|suis[- ]moi|fais (?:un|le) signe|assieds[- ]toi)/i
const acceptance=/^(?:yes|no|ok|oui|non|sure|fine|pass|actually|skip|can we|more|I can|deal|wait)\b/i

const plain=t=>t.toLowerCase().replace(/’/g,"'").replace(/[^\p{L}\p{N}']+/gu," ").trim()
const sentences=t=>t.match(/[^.!?…]+[.!?…]*/g)||[]
// Speakers can feed her voice back as the player's. Drop sentences she just said,
// but never a direct request.
export function withoutEcho(c,text){
  if(!c.gemini||!c.said||Date.now()-c.saidAt>12000)return text
  const said=sentences(c.said).map(plain).filter(Boolean)
  return sentences(text).filter(part=>{
    const heard=plain(part),words=heard.split(" ")
    if(!heard||clothingIntent(part)||simpleDirection(part))return true
    if(words.length<4)return !said.slice(-2).includes(heard)
    return !said.some(s=>{
      const own=s.split(" ")
      return words.length>=own.length*.6&&words.filter(x=>own.includes(x)).length>=words.length*.8
    })
  }).join("")
}

export function declinesMovement(text){
  return /^(?:no|no thanks|no thank you|not now|enough|leave me alone|non|pas maintenant|laisse moi)[,.!? ]*$/i.test(text.trim())
}
export function immediateStop(text){
  // A direct stop in a second clause still matters after a conditional first clause.
  const s=text.trim().replace(/’/g,"'")
  if(/^(?:(?:please|now|hey|actually|no|can you|could you|would you)[, ]+)*(?:stop|freeze|wait|cancel|arrête|attends|pause)\b/i.test(s))return true
  if(/\bdon't (?:do that|do this|touch me|come closer)[, ]+stop\b/i.test(s))return true
  return s.split(/[.!?…]+/).some(clause=>{
    if(/\b(?:if|when|until|unless|whenever|quand|lorsque|si|dès que|don't|never)\b/i.test(clause))return false
    return /(?:^|,\s*|\b(?:no|actually|please|now)\s+)(?:stop|freeze|wait|cancel|arrête|attends|pause)\b/i.test(clause.trim())
  })
}

function fallbackDelay(c,s,text){
  if(practice.test(text))return 900
  if(!c.shoot)return 0
  if(c.shoot.quick(text)!=null)return 540
  if(menuToken(s)||s.line?.npc||s.amount||c.pendingOutfit||sceneIntent(s,text)||roomIntent(text))return 900
  if(s.guided&&(alexIntent(text)||alexTopic(text)||locationIdea(text,s.actions)))return 900
  if(wardrobeTopic(text)||clothingIntent(text)||ambiguousClothes(text)||commands.test(text))return 900
  return c.shoot.status==="offered"&&acceptance.test(text)?900:0
}

export function hearPlayer(c,delta,now){
  if(typeof delta!=="string"||!delta.trim()&&!c.current)return
  const scene=c.scene()
  if(now-c.speech>(needsItem(c.current)?6500:1800))c.current=""
  if(!c.current.trim()){
    if(scene.guided)c.shoot?.reconcile()
    c.spokenMenu=menuToken(scene);c.spokenScene=sceneToken(scene)
    c.spokenLine=scene.line?.npc&&!scene.line.waiting&&/[\p{L}\p{N}]/u.test(scene.line.text||"")?scene.line.revision:null
    c.replyRevision=c.shoot?.revision
    c.spokenReaction=c.reactions?.version
    c.spokenOutfit=c.pendingOutfit
  }
  if(delta.trim()&&c.tracking){
    c.tracking=0;c.handMode=false;c.cue="";clearTimeout(c.cueTimer)
    c.append("Practice ended. Listen to the photographer.")
  }
  c.current=(c.current+delta).slice(-650)
  if(!/[\p{L}\p{N}]/u.test(delta))return
  const newTurn=c.who!=="P"||now-c.speech>1800
  c.speech=c.last=now;c.generation++
  c.history=(c.history+(newTurn?"\nP at "+Math.floor((now-c.began)/1000)+"s: ":"")+delta).slice(-1600)
  c.who="P"
  clearTimeout(c.fallback)
  if(newTurn){
    c.stopped=false
    if(scene.guided&&c.shoot?.status==="offered")c.shoot.since=now
    if(c.shoot?.due)c.shoot.due=Math.max(c.shoot.due,now+10500)
  }
  if(!c.stopped&&(immediateStop(c.current)||c.alexMove&&declinesMovement(c.current))){
    c.stopped=true;c.roomTask=null;c.pendingOutfit=null;c.alexMove=null;c.shoot?.stop()
    c.tracking=0
    Promise.resolve(c.apply("stop",false,c.id)).catch(()=>{})
  }
  const epoch=c.generation,own=withoutEcho(c,c.current).trim(),delay=own?fallbackDelay(c,scene,own):0
  // Duplex may skip its tool. Check any sentence that could be a request.
  if(delay||c.gemini&&(directionFor(own,scene)||request.test(own))){
    const act=()=>{
      if(!c.live()||epoch!==c.generation||c.seen===epoch)return
      const age=Date.now()-c.speech
      // Hold a request made on the way. It runs when she arrives.
      if(c.gemini&&age<10500&&walking(c,c.scene())){c.fallback=setTimeout(act,250);return}
      if(age<(c.gemini?11000:3000))c.direct(null).catch(e=>console.warn("Direction unavailable",e.message))
    }
    c.fallback=setTimeout(act,c.gemini?Math.max(delay,1300):delay)
  }
}

// Both delegation events and the local fallback claim the same utterance once.
export async function takeTurn(c,id){
  const expected=c.generation,quiet=c.shoot?.status==="offered"?850:480
  const valid=()=>c.live()&&(id||c.generation===expected)
  await sleep(220)
  for(let i=0;i<40&&(!c.speech||Date.now()-c.speech<quiet);i++){
    if(!valid())return
    await sleep(75)
  }
  if(!valid())return
  if(c.speech&&Date.now()-c.speech<quiet){
    if(id)c.append("Still listening. Wait for the complete reply.",id)
    return
  }
  if(!c.current.trim()||c.seen===c.generation||Date.now()-c.speech>12000){
    if(id)c.append("No new complete direction. Do not replay an earlier one.",id)
    return
  }
  const own=withoutEcho(c,c.current)
  if(!own.trim()&&!id)return
  // A player can answer before the subtitle finishes. Wait only for this
  // speaker's own response window, never carry speech into a different branch.
  const sourceLine=c.spokenLine
  if(sourceLine&&!c.stopped&&!(inJob(c.scene())&&exitRequest(c.current))){
    const epoch=c.generation
    for(let i=0;i<60&&c.live()&&epoch===c.generation;i++){
      const line=c.scene().line
      if(!line||line.waiting||line.replyTo!==sourceLine)break
      await sleep(75)
    }
    if(!c.live()||epoch!==c.generation||c.seen===epoch)return
  }
  c.seen=c.generation
  if(needsItem(c.current)){
    if(id)c.append("The player is still naming the item. Wait without making any change.",id)
    return
  }
  if(c.spokenMenu===undefined&&c.scene().guided)c.shoot?.reconcile()
  const turn={text:own.trim()?own:c.current,sourceLine,scene:c.spokenScene,bound:c.spokenMenu!==undefined,epoch:c.generation,menu:c.spokenMenu,revision:c.replyRevision,reaction:c.spokenReaction,outfit:c.spokenOutfit}
  c.current=""
  return turn
}