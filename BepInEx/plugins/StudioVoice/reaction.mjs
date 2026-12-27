// A cover alone can be modesty. The native cause and sustained negative affect
// carry different information from proximity or an arm animation.
export function expression(s){
  const active=(s.secondary||[]).filter(k=>s.coverCause||k!==s.directedCover)
  const covering=active.some(k=>/^TaparSenos\b/i.test(k))?"chest":
    active.some(k=>/^Tapar(?:Vag|Cola)\b/i.test(k))?"lower body":null
  const scores=Object.fromEntries(Array.from((s.mood||"").matchAll(/(joy|fear|anger|boredom) (\d+)/g),m=>[m[1],+m[2]]))
  const {joy=0,fear=0,anger=0,boredom=0}=scores
  const intensity=Math.max(fear,anger)
  const tone=intensity>=65?(fear>anger?"afraid":"angry"):intensity>=40?"uneasy":
    joy>=55?"cheerful":boredom>=65?"distracted":"neutral"
  return {covering,tone,distressed:intensity>=85}
}

export class Reactions {
  constructor(c){this.c=c;this.held=false;this.defer=false;this.version=0}
  observe(key,value,kind,describe){
    if((this[key]??null)===value)return
    this[key]=value
    this.c.trace?.note(kind,value||"ended")
    this.c.append(describe(value))
  }
  update(now){
    const c=this.c,s=c.scene()
    if(!s?.lead)return
    const {tone,covering,distressed}=expression(s)
    const contact=s.proximity?.contact||null,hand=s.proximity?.handTouch||null
    if(!covering||covering!==this.cover)this.cause=null
    if(covering&&s.coverCause)this.cause=s.coverCause
    // Observation stays live even when invitations have stopped.
    this.observe("hand",hand,"Hand contact",v=>v?"Hand contact at your "+v+". No assumptions about intent or agreement.":"Hand contact ended.")
    if(this.contact!==contact){
      if(contact)c.pendingOutfit=null
      c.shoot?.contactChanged?.(contact)
    }
    this.observe("contact",contact,"Native contact",v=>v?"The game detects "+v+" contact. No new activity.":"Contact ended. Allow space.")
    this.observe("cover",covering,"Cover",v=>v?"You are covering your "+v+". Let the gesture finish. Do not imply agreement or refusal.":"The covering gesture ended.")
    if(this.candidate!==tone){this.candidate=tone;this.changedAt=now}
    if(now-this.changedAt>=1000&&(this.tone!==tone||this.unsentTone)){
      this.tone=tone
      // During an accepted approach the campaign anger meter can drift upward
      // even with no hit, cover or contact. Keep it as telemetry, not a new event.
      const waiting=["preparing","waiting"].includes(c.shoot.status)&&!hand&&!contact&&!covering
      if(!this.unsentTone||!waiting)c.trace?.note("Expression",{tone,sent:!waiting})
      this.unsentTone=waiting
      if(!waiting)c.append("Your mood appears "+tone+". Use this only to color your next reply. No inference about intent, contact or a decision.")
    }
    this.defer=["afraid","angry"].includes(this.tone)||distressed
    if(distressed&&(hand||contact)&&this.cause!=="positive")this.distressSince??=now
    else this.distressSince=null
    const sustained=this.distressSince!=null&&now-this.distressSince>=650
    const negative=covering&&(this.cause==="negative"||this.cause!=="positive"&&distressed)
    if(covering||sustained){
      if(!this.held){
        this.held=true;this.version++
        c.shoot?.cancelCue?.()
        c.tracking=0;c.handMode=false;c.pendingOutfit=null
        if(c.roomTask?.key!=="resetPose")c.roomTask=null
        c.trace?.note("Body reaction",{covering,tone,contact,hand,cause:s.coverCause,paused:true})
      }
      if(!this.withdrawn&&(negative||sustained)){
        this.withdrawn=true
        c.shoot.withdraw()
        if(c.roomTask)c.roomTask.resume=false
        const speak=now>=(this.nextCue||0)
        if(speak)this.nextCue=now+20000
        c.append("The game reports distress. Pause invitations. "+(speak?"Ask for space once if needed.":"Avoid repeating yourself.")+" Listen.",null,speak?"commentary":"thinking")
      }
      this.until=now+(this.withdrawn?2000:450)
    }else if(this.held&&now>=this.until&&(!this.withdrawn||!contact&&!hand)){
      this.held=false;this.version++
      c.trace?.note("Body reaction",{tone,paused:false,withdrawn:!!this.withdrawn})
      if(this.withdrawn)c.append("The immediate reaction has settled. Leave the withdrawn proposal closed.")
      else if(c.shoot.offer)c.shoot.offer.since=now
      this.withdrawn=false
    }
  }
}
