// Deterministic room controls remain available during pauses and after an activity.
export function roomIntent(raw){
  const t=raw.toLowerCase().replace(/’/g,"'").replace(/[.!?…,“”"\s]+/g," ").trim()
    .replace(/^(?:(?:ok(?:ay)?|alright|all right|um|uh|now|hey|please|can you|could you|would you|you can|i want you to|let's) )+/,"")
    .replace(/ (?:for me|please|now|again)$/,"")
    .replace(/ and (?:tell me |say |describe )(?:what (?:do )?you (?:can )?see|your reflection|how you look)$/,"")
  if(/^(?:stand(?: (?:back )?up| straight| normally)?|get (?:back )?up|come (?:back )?upright|back (?:on|to) your feet|(?:go |come |get )?back to normal(?: mode| pose| position)?|return to (?:normal|standing)(?: mode| pose| position)?|(?:reset|end|stop|cancel|leave) (?:this |the |your )?(?:pose|animation|interaction|sex|activity)|stop having sex|lève[- ]toi|relève[- ]toi|debout|reviens à la normale)$/.test(t))return "resetPose"
  if(/^(?:(?:go|walk|move|step|come)(?: over)? (?:to|toward|towards|in front of|over to) (?:the |that )?mirror|(?:go )?(?:check|see|look at|watch) (?:yourself|your (?:outfit|reflection))(?: in (?:the |that )?mirror)?|va (?:au|devant le) miroir|regarde-toi dans le miroir)$/.test(t))return "goMirror"
  if(/^(?:(?:look|turn|glance) (?:at|in|into|to|toward|towards) (?:the |that )?mirror|face (?:the |that )?mirror|regarde (?:dans )?le miroir)$/.test(t))return "lookMirror"
  return null
}
const upright=s=>s.pose==="dePieRigida"&&!s.movementLocked&&!s.recovery?.returning&&!s.recovery?.waiting&&
  (!s.proximity||(!s.proximity.contact&&s.proximity.headHeight>1.15))
function clearPending(c){
  c.pendingOutfit=null;c.alexMove=null;c.tracking=0;c.handMode=false;c.shoot?.stop()
}
function canTravel(c,s){
  return !c.stopped&&!c.reactions?.held&&!s.line&&!s.amount&&(!s.location||s.location==="studio")
}
function current(c,task,s){
  if(task!==c.roomTask||!c.live()||s?.id!==task.actor)return false
  if(task.key==="resetPose")return true
  return canTravel(c,s)&&task.generation===c.generation&&task.reaction===c.reactions?.version
}
function remember(c,s,key,action,resume,now,speaking){
  clearPending(c)
  return c.roomTask={key,action,resume,at:now,speaking,actor:s.id,
    generation:c.generation,reaction:c.reactions?.version}
}
export async function roomAction(c,key,id,resume=c.scene()?.lead&&!c.stopped&&c.shoot?.status!=="paused"){
  const s=c.scene()
  if(!s?.mono||!c.live()||key!=="resetPose"&&!canTravel(c,s))return
  let action=key
  if(key!=="resetPose"&&!s.actions.includes(key)&&s.mirror&&s.movementLocked)action="resetPose"
  if(action==="resetPose"&&!s.actions.includes(action))action="stand"
  if(!s.actions.includes(action)){
    return c.append(key==="resetPose"&&upright(s)?"Already standing. No mode or clothing change.":"That room control is currently unavailable.",id,"commentary")
  }
  const task=remember(c,s,key,action,resume,Date.now(),true)
  task.pending=true
  let result
  try{result=await c.apply(action,false,c.id)}
  catch{result="No game confirmation"}
  task.pending=false
  if(!current(c,task,c.scene())){
    if(c.roomTask===task)c.roomTask=null
    return
  }
  c.trace?.note("Room control",{key,action,result})
  if(/unavailable|no longer|rejected|no game confirmation|interrupted|busy|another movement|failed|changed|session ended|not confirmed/i.test(result)){
    c.roomTask=null
    return c.append("Movement was not confirmed. Wait for another direction.",id,"commentary")
  }
  if(/separation/i.test(result))return c.append("Ask for room to stand. The game will release the pose once apart.",id,"commentary")
  c.append("The game has begun the requested movement. Wait for the result, without claiming success or switching roles.",id)
}
export function roomTick(c,now){
  const s=c.scene()
  if(!s?.mono||!c.live())return false
  if(s.mirror){
    const changed=c.mirrorCount!==undefined&&s.mirror.count!==c.mirrorCount
    c.mirrorCount=s.mirror.count
    if(changed&&canTravel(c,s)&&(!c.roomTask||c.roomTask.key==="resetPose")){
      const resume=s.lead&&c.shoot?.status!=="paused"
      remember(c,s,"goMirror","goMirror",resume,now,false)
    }
  }
  if(s.recovery){
    const changed=c.resetCount!==undefined&&s.recovery.count!==c.resetCount
    c.resetCount=s.recovery.count
    if(changed&&c.roomTask?.action!=="resetPose"){
      const resume=s.lead&&c.shoot?.status!=="paused"
      remember(c,s,"resetPose","resetPose",resume,now,false)
    }
  }
  const task=c.roomTask
  if(!task)return false
  if(!current(c,task,s)){c.roomTask=null;return false}
  if(task.pending)return true
  if(s.recovery?.waiting){task.waiting=true;return true}
  if(task.waiting){task.waiting=false;task.at=now}
  const looking=task.action==="lookMirror"||task.action==="goMirror"
  if(looking&&s.mirror?.looking&&s.mirror?.inView)task.firstView??=now
  else task.firstView=null
  const ready=looking?task.firstView!=null&&c.shoot?.frame>task.firstView+680:upright(s)
  if(!ready){
    if(now-task.at<18000)return true
    c.roomTask=null
    c.trace?.note("Room control timeout",task.key)
    if(task.speaking)c.append("The requested change was not confirmed. Don't claim it happened.",null,"commentary")
    return false
  }
  c.roomTask=null
  if(!looking&&task.key!=="resetPose"){
    void roomAction(c,task.key,null,task.resume)
    return true
  }
  if(task.resume&&s.lead&&!c.stopped&&!c.reactions?.held&&task.generation===c.generation)c.shoot.clear("rest",14000)
  c.trace?.note("Room control verified",{key:task.key,pose:s.pose,headHeight:s.proximity?.headHeight})
  if(task.speaking&&task.generation===c.generation)c.append(looking?
    "The mirror is in view. Inspect the live image. The reflection belongs to the people already in this room. Give one detail you can actually see, or say what blocks your view.":
    "Standing is confirmed and movement is unlocked. Acknowledge briefly. Your outfit and role are unchanged.",null,"commentary")
  return true
}
