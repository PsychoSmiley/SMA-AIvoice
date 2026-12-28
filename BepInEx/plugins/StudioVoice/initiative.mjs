import {expression} from "./reaction.mjs"
// The woman leads. Only her own pose or clothing changes on acceptance.
// Physical interaction always belongs to the player and the native game.
const yes=/^(?:(?:oh |well |um )?(?:yes|yeah|yep|sure|okay|ok|absolutely|please|go ahead|go for it|do it|of course|definitely|sounds good|why not|you can|you may|oui|vas-y|d'accord|i want to|i'd like that)(?: (?:um|yeah|please|right now|go ahead|go for it|do it|i want to|i can do that|you can|let's do it|s'il te plaît))*)$/
// Only complete replies to an identified invitation qualify. Keep conditions intact.
function affirmative(text){
  const words=text.replace(/^(?:(?:oh|um|uh|yeah well) )+/,"")
    .replace(/ (?:babe|baby|darling|honey|sweetheart|love|chérie)$/,"")
    .replace(/ (?:if you (?:want(?: to)?|like)|if you'd like|si tu veux)$/,"")
  return !/\b(?:um|uh)$/.test(words)&&yes.test(words)
}
const withdraw=/(?:^|[.!?…]\s*|,\s*)(?:please |actually |but )?(?:stop(?: a second)?|wait[, ]+stop|give me (?:a little |some )?space|step back|let['’]s (?:pause|stop|leave it)|i(?:['’]m| am) (?:not (?:okay|comfortable|ready)|uncomfortable)|i (?:changed my mind|don['’]t want (?:that|this|to)|need (?:some |a little )?(?:space|distance))|on arrête|arrête|recule)\b/i
const pass=/^(?:next please|pass please|no|no thanks|no thank you|nope|not now|not this|non|pas maintenant|skip|pass|next|something else|continue please|next idea|another idea|what else|what next|you decide|it'?s up to you decide|surprise me|autre chose|suivant)$/
const normalize=text=>text.toLowerCase().replace(/’/g,"'").replace(/[.!?…,“”"\s]+/g," ").trim()
const requests={
  comeOver:["ask to walk right over to him",/closer|come (?:over|to|right|near)|walk|join you|approch|près|rejoin/],
  removeJacket:["give a personal reason and ask about taking your jacket off",/jacket|coat|veste/],
  removeBottom:["ask about taking off your own lower outer layer, naming the garment you are wearing",/pants|trousers|skirt|shorts|bottoms|pantalon|jupe/],
  removeTop:["give a personal reason and ask if you can take your own shirt off",/shirt|\btop\b|chemise|haut/],
  removeDress:["ask to slip out of your dress",/\bdress\b|robe/],
  underwearOnly:["ask to strip down to your underwear",/underwear|lingerie|strip|underclothes|sous-vêt/],
  removeAll:["ask him directly if he'd like you to undress completely",/undress|naked|nude|strip|everything|all (?:of )?(?:my )?clothes|nothing on|all off|déshabill|nue|tout/],
  kiss:["invite him to come close and kiss you",/kiss|embrass|baiser/],
  oral:["ask directly if he'd like oral sex with you",/oral|blow ?job|go down on|fellatio|fellation|pipe/],
  partner:["ask directly if he wants to have sex with you",/\bsex\b|make love|sleep (?:with|together)|coucher|faire l'amour/],
  stand:["ask if he wants you to stand up",/stand|upright|debout|lève/],
  removeShoes:["ask to slip your shoes off",/shoes|boots|heels|barefoot|chaussures|pieds/],
  removeGlasses:["ask to take your glasses off",/glasses|lunettes/],
  removeAccessory:["ask to take your choker or jewellery off",/choker|necklace|bracelet|accessory|collier/],
  overShoulderL:["ask him to watch you look back over your shoulder",/shoulder|look back|épaule/],
  kneel:["ask whether he wants you to kneel",/kneel|knees|genoux/],
  lean:["invite him to watch you lean forward",/lean|bend|pench/],
  turnAround:["ask to turn around for him",/turn|around|tourne/]
}
// Match complete terms only. Discussion about an action is not an invitation.
const matchers=Object.fromEntries(Object.entries(requests).map(([k,[,pattern]])=>
  [k,new RegExp("(?<![\\p{L}\\p{N}])(?:"+pattern.source+")(?![\\p{L}\\p{N}])","u")]))
const invitation=/(?:^|\s)(?:(?:can|could|may|shall|should|would) (?:i|we|you)|(?:do you |you )?want|how about|ready for|let's|veux.tu|tu (?:veux|voudrais|aimerais)|on peut|ça te dit)\s+(?:(?:like|a|an|to|me|us|you|some|give|get|have|try|share|come|closer|and|my|a little|que|je|te|un|une)\s+)*(?:kiss|oral(?: sex)?|blow ?job|go down on|sex|make love|sleep together|embrasse|baiser|fellation|pipe|faire l'amour)(?: (?:you|me|him|with me|with you|right now|now|here|tonight|together|please|too|first|instead|a little|on the (?:cheek|lips))){0,3}$/

const approach=/(?:^|\s)(?:(?:can|could|may|shall|should) i |(?:want|like) me to |(?:mind|okay|ok|alright) if i )(?:(?:walk|come|move|step|get) (?:right |a little |a bit )?(?:over(?: to you)?|closer(?: to you)?|to you|nearer(?: to you)?)|join you)(?: (?:now|please|here|instead|a little|a bit))?$/
function spokenKey(text){
  if(/\b(?:or|don't|never|not|instead of|did i|why|no|shouldn't|wouldn't|can't|didn't|prefer|rather|can i stop)\b/.test(text))return null
  if(/\b(?:ask|conversation|question|discuss|think about|talk|tell|describe|explain|mean|remember|ever|usually|name|story|photo of|idea of|someone|someone else|film|dream|song|book|parler|discuter|raconter)\b/.test(text))return null
  if(!/\b(?:can|could|would|may|shall|should|will|want|like|ready|how about|what if|let's|do you|is it|is that|mind|veux|voudrais|puis|peux|envie|si on|on peut|ça te dit|tu aimerais)\b/.test(text))return null
  let keys=Object.keys(requests).filter(k=>matchers[k].test(text))
  if(keys.some(k=>["kiss","oral","partner"].includes(k))&&!invitation.test(text))return null
  if(keys.includes("turnAround")&&!/\b(?:turn (?:around|round|my body)|me tourne)\b/.test(text))return null
  if(keys.includes("overShoulderL")&&!/\b(?:over my shoulder|look back|regarde par.dessus)\b/.test(text))return null
  if(keys.some(k=>k.startsWith("remove")||k==="underwearOnly")){
    if(/\b(?:your (?:shirt|pants|shoes|jacket|clothes)|put (?:on|back)|keep (?:my|this)|wear|color|colour)\b/.test(text))return null
    if(!/\b(?:take|slip|kick|pull|drop|slide|strip|undress|ditch|lose|remove|off|barefoot|naked|nude|down to|enlève|retire|déshabill\w*|nue)\b/.test(text))return null
  }
  if(/\b(?:did you|have you|what (?:is|are)|how was|remember|yesterday|was i|was that|like my)\b/.test(text))return null
  if(keys.includes("oral")&&/\boral sex\b/.test(text))keys=keys.filter(k=>k!=="partner")
  if(keys.includes("underwearOnly")&&/down to|keep|leave/.test(text))keys=keys.filter(k=>k!=="removeAll")
  if(keys.includes("kiss"))keys=keys.filter(k=>k!=="comeOver")
  if(keys.includes("comeOver")&&!approach.test(text)&&!/(?:je (?:m'approche|te rejoigne)|puis-je (?:m'approcher|te rejoindre))(?: de toi| un peu)?$/.test(text))return null
  return keys.length===1?keys[0]:null
}
const blocked=/reject|unavailable|no longer|failed|changed|not confirmed|partial|no game confirmation|another movement|interrupted|session ended|busy|blocked/i
const invite=new Set(["kiss","oral","partner"])
const setup={kiss:"comeClose",oral:"sitOnGround",partner:"doggyA"}
const seated=s=>/^sitGround/i.test(s.pose)
function can(s,key){
  const p=s.proximity
  if(!s.lead||s.line||s.amount||!p||p.contact||expression(s).covering)return false
  if(key==="comeOver")return p.distance>1.55&&s.actions.includes(key)
  if(key==="kiss")return p.canKiss&&(p.distance<.8||s.actions.includes("comeClose"))
  if(key==="oral")return p.canOral&&(seated(s)||s.actions.includes(setup.oral))
  if(key==="partner")return p.canPartner&&s.wardrobeReady&&!p.outfitBlocks&&(/^doggy/i.test(s.pose)||s.actions.includes(setup.partner))
  return s.actions.includes(key)
}
function prepared(s,key){
  const p=s.proximity
  if(!p)return false
  if(key==="oral")return seated(s)&&p.headHeight<1.2
  if(key==="partner")return /^doggy/i.test(s.pose)&&p.headHeight<1.12
  if(key==="kiss")return p.distance<.81&&!s.movementLocked
  if(key==="comeOver")return p.distance<1.55&&!s.movementLocked
  if(key==="stand")return !s.movementLocked&&p.headHeight>1.15
  if(key==="kneel")return /^kneel/i.test(s.pose)&&p.headHeight<1.35
  if(key==="lean")return /lean|inclin|forwardBend/i.test(s.pose)
  if(key==="overShoulderL")return s.secondary?.some(k=>/MirarAtras/i.test(k))
  return false
}
export function introductionForModel(s,offer){
  if(expression(s).covering||expression(s).distressed)return "Greet him quietly in character. Leave the activity paused."
  if(s.proactive&&!offer)return "Greet him first as "+s.name+". Make the greeting personal. Let your approach finish before asking a question. No request for instructions."
  return "Speak first as "+s.name+". Give him a short, personal greeting. "+
    (offer?"In the same breath, "+offer.request+". Ask one clear question and wait.":"Let him know you'd like to take the lead. Wait for the first invitation.")
}
export class Initiative{
  constructor(c){
    this.c=c;this.used=new Set();this.declined=new Set();this.revision=0;this.completed=0
    this.status="ready";this.due=0;this.lastWord=0;this.phrase="";this.offer=null;this.lastContact=null
    this.idleMoves=new Set()
    this.arrival=!!c.scene().proactive
    if(!this.arrival)this.next(false)
  }
  get brief(){
    const o=this.offer
    return o?{action:o.key,request:o.text,setup:setup[o.key]||o.key,asked:!!o.asked}:null
  }
  get display(){return {status:this.status,offer:this.brief,activity:this.activity?.key,asked:this.used.size}}
  quiet(now,delay=0){
    const c=this.c
    return !c.stopped&&!c.pendingOutfit&&!c.roomTask&&!c.tracking&&!c.reactions?.held&&
      now>=(c.playingUntil||0)&&now-Math.max(c.last||0,this.lastWord)>=delay&&
      !(c.current?.trim()&&now-c.speech<12000)
  }
  stamp(){return {revision:this.revision,epoch:this.c.generation,version:this.c.reactions?.version}}
  valid(stamp){
    const c=this.c
    return c.live()&&!c.stopped&&!c.reactions?.held&&stamp.revision===this.revision&&
      stamp.epoch===c.generation&&stamp.version===c.reactions?.version
  }
  // Only retract our own undelivered, unsolicited cue. Delegation replies must survive.
  cancelCue(){
    if(!this.cue)return
    const queue=this.c.events,index=queue?.indexOf(this.cue)
    if(index>=0)queue.splice(index,1)
    this.cue=null
  }
  tell(text,id=null,speak=true){
    if(speak)this.cancelCue()
    const c=this.c,before=c.events?.length
    c.append(text,id,speak?"commentary":"thinking")
    if(speak&&!id&&c.events?.length>before)this.cue=c.events.at(-1)
  }
  stop(){
    this.arrival=false;this.after=null;this.lastContact=null
    this.clear("paused",0)
  }
  withdraw(){
    const key=this.offer?.key||this.activity?.key
    const walking=this.status==="preparing"&&["comeOver","kiss"].includes(key)
    if(key)this.declined.add(key)
    this.c.pendingOutfit=null
    this.stop()
    this.c.trace?.note("Invitation withdrawn",{key,walking})
    if(walking)this.c.apply("stop",false,this.c.id).catch(()=>{})
  }
  clear(status,delay,after=null){
    this.cancelCue()
    this.arrival=false;this.after=after
    this.offer=null;this.activity=null;this.status=status;this.phrase="";this.revision++
    this.due=Date.now()+delay
  }
  clarify(message,id){this.stop();this.tell(message+" Wait without changing anything.",id)}
  next(speak=true,id=null,preferred=null){
    const s=this.c.scene()
    if(!this.c.live()||this.c.stopped||!s.lead||s.line||s.amount||s.proximity?.contact||this.c.reactions?.held||expression(s).covering)return
    if(this.c.reactions?.defer||expression(s).distressed){
      if(preferred){
        this.stop()
        this.tell("Hold off on that suggestion. No action or substitute.",id,false)
      }else this.due=Date.now()+2500
      return
    }
    const usable=k=>!this.used.has(k)&&!this.declined.has(k)&&can(s,k)
    const layers=s.proactive&&s.traits?.includes("outgoing")?["removeBottom","removeTop"]:["removeTop","removeBottom"]
    const outer=["removeJacket","removeDress",...layers,"underwearOnly"]
    const first=!s.proactive&&this.used.size===0&&usable("comeOver")?"comeOver":null
    const layer=outer.some(k=>this.used.has(k))?null:outer.find(usable)
    const want=preferred||this.after
    // Do not turn a blocked or declined request into an unrelated proposal.
    let key=want&&!this.declined.has(want)&&can(s,want)?want:null
    if(!key&&want==="partner"&&!this.declined.has(want)&&s.proximity?.canPartner&&s.proximity.outfitBlocks&&usable("removeAll")){
      this.after="partner";key="removeAll"
    }
    if(want&&!key){
      this.stop()
      if(speak)this.tell("That suggestion is currently unavailable. Leave it there and listen. No substitute.",id)
      return
    }
    if(!key)key=first||layer||["oral","removeAll","partner","stand","kiss","comeOver","removeShoes","overShoulderL","turnAround","lean","kneel"].find(usable)
    if(!key){
      if(!s.proximity||!s.wardrobeReady){this.clear("ready",1200);return}
      this.stop()
      if(speak)this.tell("Leave the initiative with him for a while. Stay in the conversation without offering a photo pose.",id,false)
      return
    }
    if(this.after===key)this.after=null
    this.phrase=""
    this.used.add(key);this.revision++;this.status="offered";this.activity=null
    const garment=key.startsWith("remove")&&key!=="removeAll"?s.choices?.[key]:null
    const text=requests[key][0]+(garment?" (current game item: "+garment+")":"")
    this.offer={key,text,spoken:"",since:Date.now(),prompted:false,revision:this.revision}
    this.c.trace?.note("Her invitation",this.brief)
    if(speak)this.tell("In your own words, "+this.offer.text+". Ask only that. Wait for his answer.",id)
  }
  hear(delta){
    if(!delta||this.status==="paused")return
    const now=Date.now()
    this.phrase=((now-this.lastWord<2500?this.phrase:"")+delta).slice(-280)
    this.lastWord=now
    if(withdraw.test(this.phrase.trim())){this.withdraw();return}
    if(this.status==="contact"||this.activity||this.c.reactions?.held||this.c.pendingOutfit)return
    if(this.offer)this.offer.spoken=(this.offer.spoken+delta).slice(-600)
    const parts=this.phrase.split("?")
    this.phrase=parts.pop()
    for(const part of parts)this.question(normalize(part.split(/[.!]/).at(-1)),now)
  }
  question(question,now){
    const key=spokenKey(question)
    if(this.offer&&key===this.offer.key){
      if(!this.offer.asked||this.offer.question!==question)this.offer.revision=++this.revision
      this.offer.asked=true;this.offer.question=question
      return
    }
    if(this.offer){
      // A newer question invalidates a reply already in flight.
      if(this.offer.asked)this.offer.revision=++this.revision
      this.offer.asked=false;this.offer.question=null
    }
    if(!key)return
    if(this.c.reactions?.defer||this.c.reactions?.held||this.declined.has(key)||!can(this.c.scene(),key))return
    this.cancelCue();this.arrival=false;this.after=null
    this.offer={key,text:requests[key][0],asked:true,question,spoken:question,since:now,prompted:false,revision:++this.revision}
    this.used.add(key);this.status="offered"
    this.c.trace?.note("Spontaneous invitation",this.brief)
  }
  quick(raw){
    const t=normalize(raw)
    if(pass.test(t)){
      if(!this.offer&&/^(?:no|non|not |pas maintenant|pass|skip)/.test(t))return "halt"
      return this.offer?"pass":"next"
    }
    if(/^(?:resume|start again|continue|keep going|go on|your turn|what do you want to do|you choose|it'?s up to you|let's do something more spicy)$/.test(t))return "next"
    if(/^(?:please |let's |can we |i want to |i wanna |i'd like to )?(?:have sex(?: with you)?|make love|do it together)$/.test(t))return "ask:partner"
    if(/^(?:how about |i want |let's (?:try |have )?|can we (?:try |have )?)?(?:a )?(?:blow ?job|oral(?: sex)?)$/.test(t))return "ask:oral"
    if(affirmative(t))return this.offer?"agree":"ack"
    return null
  }
  async handle(intent,id){
    if(!this.c.live())return
    const o=this.offer
    if(intent==="halt"){
      this.stop()
      const stamp=this.stamp()
      if(this.c.scene().actions.includes("stop"))await this.c.apply("stop",false,this.c.id)
      if(!this.valid(stamp))return
      return this.tell("He wants to stop. Pause the scene.",id,false)
    }
    if(this.c.stopped||this.c.reactions?.held)return
    if(intent==="ack")return this.tell("No unanswered invitation. Do not repeat an earlier action.",id,false)
    if(intent==="pass"||intent==="next"||intent.startsWith("ask:")){
      if(o&&intent==="pass")this.declined.add(o.key)
      this.after=null
      if(["comeOver","kiss"].includes(this.activity?.key)){
        const stamp=this.stamp()
        await this.c.apply("stop",false,this.c.id)
        if(!this.valid(stamp))return
      }
      this.clear("ready",2500)
      if(intent==="pass")return this.tell("He passed. Drop that idea without pushing. Let him speak.",id,false)
      if(!this.c.scene().proximity?.contact)this.next(true,id,intent.startsWith("ask:")?intent.slice(4):null)
      return
    }
    if(!o||intent!=="agree")return
    if(Date.now()-o.since>75000)return this.clarify("That invitation has expired.",id)
    if(!o.asked||!o.question||spokenKey(o.question)!==o.key){
      o.since=Date.now()
      return this.tell("Your last question was unclear. Ask directly in one sentence: "+o.text+". No movement yet.",id)
    }
    const s=this.c.scene(),key=o.key
    if(!can(s,key)&&!(key==="comeOver"&&prepared(s,key)))return this.clarify("That setup changed. Explain briefly and wait.",id)
    this.cancelCue();this.offer=null;this.revision++
    const act=this.activity={key,start:Date.now(),from:s.heading,asked:false}
    this.status="preparing"
    const command=invite.has(key)?setup[key]:key
    if(!command||prepared(s,key)){
      if(invite.has(key))return this.waitForPlayer(act,id)
      this.clear("completed",3600)
      return this.tell("That position is already reached. Wait for the next idea.",id,false)
    }
    this.c.trace?.note("Accepted invitation",{key,command})
    const stamp=this.stamp()
    act.sending=true
    let result
    try{result=await this.c.apply(command,false,this.c.id)}
    catch{result="No game confirmation"}
    act.sending=false
    if(!this.c.live()||act!==this.activity||stamp.revision!==this.revision)return
    if(!this.valid(stamp)){
      this.clear("interrupted",8000);return
    }
    if(blocked.test(result)){
      this.clear("blocked",9000)
      return this.tell("The attempt didn't complete. Don't claim success or retry on your own.",id)
    }
    if(/^remove/.test(key)||key==="underwearOnly"){
      const after=this.c.scene()
      if(!/^Removed /.test(result)||!after.wardrobeReady||after.clothes.length>=s.clothes.length)
        return this.clarify("The outfit change was not verified. Wait.",id)
      this.clear("changed",5200,key==="removeAll"?this.after:null)
      return this.tell("The agreed clothing change is confirmed. Give one personal reaction if it fits. No extra request yet.",id,false)
    }
    this.tell("He agreed. Let your movement play out. Do not claim contact.",id,false)
  }
  waitForPlayer(act,id=null){
    this.status="waiting";act.start=Date.now()
    this.tell("In this fictional scene your invitation was accepted and your setup is ready. He controls his own movement. Give one short natural cue if he is too far away. No physical contact is detected yet. Wait for a change.",id)
  }
  arrive(s,now){
    this.arrival=false
    this.used.add("comeOver")
    if(s.proximity?.distance>1.8&&can(s,"comeOver")&&!this.c.reactions?.defer){
      this.activity={key:"comeOver",start:now}
      this.status="preparing";this.revision++
      this.moveOnOwn("comeOver")
    }else this.due=now+3500
  }
  moveOnOwn(key){
    const c=this.c,stamp=this.stamp()
    c.trace?.note("Initiative",key)
    c.apply(key,false,c.id).then(result=>{
      if(!this.valid(stamp))return
      c.trace?.note("Initiative result",{key,result})
      if(blocked.test(result)){
        if(key==="comeOver")this.clear("ready",3200)
        return
      }
      this.tell("You initiated "+key+". Check your current position before saying anything. No need to narrate it.",null,false)
    }).catch(()=>{if(this.valid(stamp)&&key==="comeOver")this.clear("ready",3200)})
  }
  idleMove(s,now){
    const p=s.proximity
    if(!s.proactive||s.movementLocked||s.hand||s.secondary?.length||p?.handTouch||p?.contact||
      this.c.reactions?.defer||!this.quiet(now,4800)||now<(this.nextMove||0))return
    const style=s.traits?.includes("shy")?["handWaist","overShoulderL","overShoulderR"]:["overShoulderL","handWaist","overShoulderR"]
    const key=style.find(k=>s.actions.includes(k)&&!this.idleMoves.has(k))
    if(!key)return
    this.idleMoves.add(key);this.nextMove=now+11500
    this.moveOnOwn(key)
  }
  guide(a,p,now){
    if(!p||a.guided||now-a.start<8500||!this.quiet(now,3400)||p.contact||p.handTouch||this.c.reactions?.defer)return
    const cue=p.playerForward<0?"He is facing away. Invite him to turn toward you.":
      Math.abs(p.playerRight)>.45?"You are to his "+(p.playerRight>0?"right":"left")+". Help him face you.":
      p.distance>1.05?"There is still a gap. Invite him a step closer if you want to.":
      "You are close, but the game has not detected contact. Give him room to respond. He can also ask to stand or switch activities."
    a.guided=true
    this.c.trace?.note("Waiting for player",{activity:a.key,distance:p.distance,angle:p.angle})
    this.tell("The same invitation is still open. "+cue+" One brief, natural line at most. Do not repeat the proposal or narrate game state.")
  }
  contactChanged(contact){
    if(this.status==="paused"||this.lastContact===contact)return
    this.lastContact=contact
    this.arrival=false
    this.clear(contact?"contact":"rest",contact?0:14000)
  }
  tick(now){
    if(this.status==="paused"||!this.c.live()||this.c.stopped||this.c.reactions?.held)return
    const s=this.c.scene()
    if(!s?.lead||s.line||s.amount||this.c.tracking||this.c.roomTask)return
    const p=s.proximity,a=this.activity
    if(p?.contact||this.lastContact){
      this.contactChanged(p?.contact||null)
      return
    }
    if(this.c.pendingOutfit||p?.controls===false)return
    if(this.arrival&&!this.offer&&!a){
      if(this.c.speech||this.c.stopped){this.arrival=false;this.due=now+4500;return}
      if(!p?.controls||p.handTouch||this.c.reactions?.defer||expression(s).distressed)return
      this.arrive(s,now);return
    }
    if(this.offer){
      const o=this.offer
      if(now-o.since>75000){this.stop();return}
      if(s.wardrobeReady&&(/^remove/.test(o.key)||o.key==="underwearOnly")&&!s.actions.includes(o.key)&&!s.movementLocked){
        this.clear("changed",4500)
        this.tell("That clothing option is no longer available. Drop it and check the outfit before suggesting another.",null,false)
        return
      }
      if(p?.handTouch||this.c.reactions?.defer)return
      if(o.asked&&now-o.since>5500)this.idleMove(s,now)
      if(!o.asked&&!o.prompted&&now-o.since>11000&&this.quiet(now,3800)){
        o.prompted=true;this.tell("Take the initiative now. "+o.text+". One direct question.")
      }
      return
    }
    if(a){
      if(a.sending)return
      if(this.status==="waiting"){
        if(!prepared(s,a.key)&&!s.movementLocked){
          this.clear("changed",7000)
          this.tell("That setup has ended. Drop the previous invitation and listen.",null,false)
        }else this.guide(a,p,now)
        return
      }
      if(prepared(s,a.key)||a.key==="turnAround"&&Math.abs((s.heading-a.from+540)%360-180)>115){
        if(invite.has(a.key))return this.waitForPlayer(a)
        this.clear("completed",3600);return
      }
      if(now-a.start>12500){this.clear("blocked",6500);this.tell("You didn't reach the requested position. Allow him to steer.",null,false)}
      return
    }
    if(!p?.handTouch&&now>=this.due&&this.quiet(now,2300)&&(!s.movementLocked||s.actions.includes("stand")))this.next()
  }
}
