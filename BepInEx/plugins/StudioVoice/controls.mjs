import {declinesMovement} from "./turns.mjs"
import {roomIntent,roomAction} from "./room-actions.mjs"
import {alexIntent,locationIdea} from "./alex.mjs"
import {clothingIntent,ambiguousClothes,readyFor} from "./wardrobe.mjs"
import {sceneIntent,choose,inJob,optionsCue,mapCue} from "./story.mjs"

export const needsDirector=Symbol("unresolved direction")

async function changeOutfit(c,intent,id,epoch){
  const s=c.scene(),shoot=c.shoot,key=intent.key
  const action=s.choices?.[key]
  const ready=readyFor(s,key)
  if(!ready&&!s.actions.includes(key)){
    const message="That exact wardrobe change is not available in the current outfit. Do not substitute another item. Ask what they prefer."
    if(s.guided&&intent.conditional)return shoot.clarify(message,id)
    return c.append(message,id,"commentary")
  }
  const offer=s.guided&&intent.conditional&&shoot.status==="offered"?shoot.offer:null
  if(intent.conditional&&!intent.confirmed&&!ready){
    c.pendingOutfit={key,offer,expires:Date.now()+25000}
    if(offer)shoot.status="wardrobe"
    return c.append("The game supports this condition. Check once whether to "+action+(offer?" and then "+offer.text:"")+". Ask a short question. Wait for a clear answer, without repeating a price.",id,"commentary")
  }
  if(!intent.conditional&&shoot?.offer?.key===key&&shoot.status==="offered"&&(!s.lead||shoot.offer.asked))return shoot.handle("agree",id)
  c.trace?.note("Wardrobe request",{key,conditional:!!intent.conditional})
  const version=shoot?.revision,reaction=c.reactions?.version
  const result=ready?"Already in the requested state.":await c.apply(key,false,c.id)
  if(!c.live()||c.generation!==epoch||shoot?.revision!==version)return
  c.reactions?.update(Date.now())
  if(c.reactions?.version!==reaction)return
  const after=c.scene()
  const changed=ready||/^(Removed|Restored) /.test(result)&&(key!=="removeAll"&&key!=="dressAll"||readyFor(after,key))
  if(!changed){
    if(offer)return shoot.clarify("The wardrobe change did not complete. Leave the pose on hold.",id)
    return c.append("The game did not verify the wardrobe change. "+result,id,"commentary")
  }
  if(s.lead&&!c.reactions?.held)shoot.clear("changed",5500)
  if(offer&&shoot.offer===offer){
    c.append("Wardrobe condition met. Check the agreed pose next.",null,"thinking")
    return shoot.handle("agree",id)
  }
  c.append("Confirmed wardrobe change. "+JSON.stringify({action:action||key,visible:after.clothes})+". Acknowledge the exact result briefly. Do not invent a restriction or name internal IDs.",id,"commentary")
}
export async function moveAlex(c,action,id){
  const s=c.scene()
  if(s.guided&&s.alex?.action&&action==="alexBack"){
    c.alexMove=null
    await c.apply("stop",false,c.id)
    return c.append("You stopped. Let them choose what happens next.",id)
  }
  if(!s.guided||!s.actions.includes(action))return c.append("That movement isn't available right now. Don't substitute a pose or a dialogue.",id,"commentary")
  c.pendingOutfit=null;c.shoot.stop()
  const move=c.alexMove={action,last:s.alex?.serial||0,at:Date.now()}
  const epoch=c.generation
  const reply=await c.apply(action,false,c.id)
  if(!c.live()||c.alexMove!==move||epoch!==c.generation)return
  if(!/started moving/i.test(reply)){
    c.alexMove=null
    return c.append("No movement confirmed. "+reply,id,"commentary")
  }
  c.append("You're moving now. Let the action speak. Do not talk about camera angles or claim contact before confirmation.",id)
}
export function watchAlex(c,now){
  const m=c.alexMove,a=c.scene()?.alex
  if(!m)return
  if(!a||m.last===a.serial){
    if(now-m.at>24000){c.alexMove=null;c.append("No movement confirmation. Do not claim success.")}
    return
  }
  m.last=a.serial;m.at=now
  c.trace?.note("Alex movement",a)
  if(a.phase==="blocked"){
    c.alexMove=null
    c.append("You couldn't finish that movement. "+a.outcome+". Say what got in the way in one short line. No invented refusal or repeat.",null,"commentary")
  }else if(a.phase==="contact"){
    m.contact=true
    c.append("The game measured contact for "+m.action+". React naturally if appropriate. Leave room for them to speak.")
  }else if(a.phase==="done"||a.phase==="stopped"){
    c.alexMove=null
    if(a.phase==="done"&&/^alex(?:Near|Left|Right|Back|Face)$/.test(m.action)&&c.shoot.status==="paused"){
      c.shoot.status="ready";c.shoot.paused=false;c.shoot.due=now+12000
    }
    c.append("Movement ended: "+a.outcome+". Let them react. Do not narrate a status report.")
  }
}

// A local reply consumes the turn. Only an unrecognized direction reaches the planner.
export async function handleLocal(c,id,turn,raw,menu){
  const {text,epoch,revision:replyRevision}=turn
  const active=c.shoot
  const control=raw.mono&&!inJob(raw)&&roomIntent(text)
  if(control==="resetPose"&&!menu&&!raw.amount)return roomAction(c,control,id)
  if(c.stopped)return c.append("Stop. Wait quietly.",id)
  const intent=sceneIntent(raw,text)
  if(intent==="help")return c.append(optionsCue(raw),id,"commentary")
  if(intent==="maps")return c.append(mapCue(raw),id,"commentary")
  const selected=menu&&intent!=="goOffice"&&choose(raw,text)
  if(selected==="invalid"||intent==="invalid")return c.append(optionsCue(raw),id,"commentary")
  // A question like “What brings you here?” can be a line of dialogue in its own right.
  if(menu&&!selected&&intent!=="goOffice")return needsDirector
  if(c.reactions?.held&&intent!=="releasePose"){
    const outfit=clothingIntent(text)
    if(outfit&&!outfit.conditional&&/^(dressAll|putOn)/.test(outfit.key))
      return changeOutfit(c,outfit,id,epoch)
    return c.append("The interaction is paused. Stay in conversation without repeating the request.",id)
  }
  if(selected||intent){
    const key=selected||intent
    if(!raw.actions.includes(key))return c.append("That step is unavailable here. "+optionsCue(raw),id,"commentary")
    const result=await c.apply(key,false,c.id)
    c.trace?.note("Spoken control",{key,result})
    if(!c.live()||c.generation!==epoch)return
    if(/unavailable|no longer|rejected|changed|not confirmed|no game confirmation|pending|interrupted/i.test(result))
      return c.append("No change confirmed. "+optionsCue(c.scene()),id,"commentary")
    return c.append(menu?"Let the scene continue. Do not speak for the caller.":"Input sent. Wait for the next game update.",id)
  }
  if(control&&!menu&&!raw.amount)return roomAction(c,control,id)
  if(active&&raw.guided&&!c.stopped){
    const actorAction=alexIntent(text)
    if(actorAction)return moveAlex(c,actorAction,id)
    if(c.alexMove&&declinesMovement(text)){c.alexMove=null;active.stop();return c.append(await c.apply("stop",false,c.id),id)}
    const place=locationIdea(text,raw.actions)
    if(place)return active.suggest(place,id)
    if(/\b(what next pose|what(?:'s| is) next|what (?:other )?pose should i|next pose|different idea|continue,? please)\b/i.test(text))
      return active.handle("resume",id)
    if((c.alexMove||active.status==="paused")&&/^(?:yes|sure|ok(?:ay)?|yeah|yes,? please|oui)[.,! ]*$/i.test(text.trim()))
      return c.append("Listen. There is no new pose or action to start.",id)
  }
  if(raw.amount){
    const answer=text.trim().toLowerCase().replace(/[.!?]+$/,"")
    const value=answer.match(/^(?:pay |offer |make it )?\$?(\d{1,7})(?: dollars?)?$/)
    if(/^(?:no|non|cancel|pass|never mind)$/.test(answer))return c.append(await c.apply("cancelAmount",false,c.id),id,"commentary")
    if(!value||Number(value[1])<raw.amount.min||Number(value[1])>raw.amount.max)
      return c.append("Ask for an explicit in-game amount from "+raw.amount.min+" to "+raw.amount.max+", or cancel. No amount has been sent.",id,"commentary")
    return c.append(await c.apply("gameAmount",false,c.id,Number(value[1])),id,"commentary")
  }
  if(active&&!raw.guided&&!raw.lead&&!c.greeted&&raw.actions.includes("greet")&&
     /^(?:hi|hello|hey|bonjour|salut)(?:[\s!.,-]+(?:there|nice to meet you|good to meet you|enchanté|ravi de te rencontrer|\w{1,20}))?[.! ,]*$/i.test(text.trim())){
    const result=await c.apply("greet",false,c.id)
    c.greeted=/greeting started/i.test(result)||!!c.scene()?.line
    if(!c.live()||c.generation!==epoch)return
    return c.append(c.greeted?"The greeting started. Wait for your own dialogue.":"The greeting has not started yet.",id)
  }
  if(active&&!menu&&!raw.line&&!c.stopped&&!inJob(raw)){
    const pending=c.pendingOutfit;c.pendingOutfit=null
    if(pending){
      const valid=pending.expires>Date.now()&&(!turn.bound||turn.outfit===pending)&&(!pending.offer||active.offer===pending.offer)
      if(pending.offer&&active.offer===pending.offer)active.status="offered"
      if(valid&&/^(?:yes|sure|ok(?:ay)?|go ahead|do it|yes please|oui|vas-y|d'accord)[.! ]*$/i.test(text.replace(/,/g,"").trim()))
        return changeOutfit(c,{key:pending.key,conditional:true,confirmed:true},id,epoch)
      if(!valid||/^(?:no|non|pass|skip|cancel)\b/i.test(text.trim()))
        return active.clarify("The outfit change was not confirmed. Leave everything unchanged.",id)
      if(pending.offer)active.stop()
    }
    const intent=clothingIntent(text)
    if(intent)return changeOutfit(c,intent,id,epoch)
    if(ambiguousClothes(text))return active.clarify("The player hasn't specified a garment. Ask which available item they mean and wait. Never choose for them.",id)
    if(active.status==="choice"&&/^(?:no[, ]+)?(?:i want to do it|ok(?:ay)?|yes|sure|do it|go ahead)[.!? ]*$/i.test(text.trim()))
      return c.append("There is no agreed replacement. Invite them to name a specific alternative.",id,"commentary")
  }
  const quick=menu||raw.line||inJob(raw)?null:active?.quick(text)
  if(active&&replyRevision!==undefined&&replyRevision!==active.revision&&quick!=null&&!["halt","next","resume"].includes(quick)){
    c.trace?.note("Offer superseded",{replyRevision,current:active.revision})
    return c.append("That reply preceded the change of invitation. No action.",id)
  }
  // She may have asked in words we did not track. Leave the yes for Gemini's own request.
  if(c.gemini&&(quick==="ack"||quick==="agree"&&!active.offer?.asked)){
    if(id)return needsDirector
    c.current=text;c.seen=0;return
  }
  if(quick!=null&&!raw.line){c.trace?.note("Offer response",quick);return active.handle(quick,id)}

  return needsDirector
}