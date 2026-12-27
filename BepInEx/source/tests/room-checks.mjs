import assert from "node:assert/strict"
import {roomIntent,roomAction,roomTick} from "../../plugins/StudioVoice/room-actions.mjs"

for(const phrase of ["Stand up","Okay, um, you can stop the sex","Go back to normal mode","Can you stand back up?","Lève-toi"])assert.equal(roomIntent(phrase),"resetPose",phrase)
for(const phrase of ["Go to the mirror","Walk over to the mirror and tell me what you see","Can you look at yourself in the mirror?","Va devant le miroir"])assert.equal(roomIntent(phrase),"goMirror",phrase)
for(const phrase of ["Look in the mirror","Turn to the mirror","Face the mirror"])assert.equal(roomIntent(phrase),"lookMirror",phrase)
for(const phrase of ["I don't want you to stand up","Could you explain how to stand up?","Try a standing pose later","Go back to my outfit","Where is the mirror?","Do not look in the mirror","What do you see in the mirror?"])assert.equal(roomIntent(phrase),null,phrase)

const s={id:"one",lead:true,mono:true,actions:["stand","resetPose"],movementLocked:true,pose:"doggy_ApoyoManosRodillas",
  recovery:{count:0,waiting:false,returning:false},proximity:{contact:"partner",headHeight:.51},mirror:{count:0,looking:false,inView:false}}
const actions=[],messages=[]
const c={scene:()=>s,id:"one",live:()=>true,shoot:{stop(){this.status="paused"},clear(status){this.status=status}},
  append:line=>messages.push(line),apply:async action=>{actions.push(action);return s.proximity.contact?"Waiting for separation.":"Standing requested."}}
const t=Date.now()
roomTick(c,t)
await roomAction(c,"goMirror")
s.recovery.count++;s.recovery.waiting=true
roomTick(c,t+22000)
assert.deepEqual(actions,["resetPose"])
s.recovery.waiting=false;s.recovery.returning=true;s.proximity.contact=null;s.pose="dePieRigida"
roomTick(c,t+22500)
assert.equal(actions.length,1)
s.movementLocked=false;s.recovery.returning=false
roomTick(c,t+22700)
assert.equal(actions.length,1)
s.actions.push("goMirror");s.proximity.headHeight=1.65
roomTick(c,t+23500)
assert.deepEqual(actions,["resetPose","goMirror"])
await Promise.resolve()
c.roomTask.at=t+23500
s.mirror={count:1,looking:true,inView:true};c.shoot.frame=t+22500
roomTick(c,t+24500)
assert(c.roomTask)
c.shoot.frame=t+25500
roomTick(c,t+25500)
assert.equal(c.roomTask,null)
assert.equal(messages.filter(m=>m.startsWith("The mirror is in view")).length,1)
s.recovery.count++
assert(roomTick(c,t+26000))
assert.equal(c.roomTask,null)
assert.equal(actions.length,2)
// A superseding utterance cancels the chained walk, even if the stand completed.
s.actions=["resetPose"];s.movementLocked=true;s.pose="kneel"
c.generation=3
await roomAction(c,"goMirror")
s.actions.push("goMirror");s.pose="dePieRigida";s.movementLocked=false
c.generation++
roomTick(c,t+30000)
assert.equal(c.roomTask,null)
assert.equal(actions.at(-1),"resetPose")
const count=actions.length
c.reactions={held:true,version:1}
await roomAction(c,"goMirror")
assert.equal(actions.length,count)
c.reactions.held=false
let release
c.apply=()=>new Promise(resolve=>{release=resolve})
const pending=roomAction(c,"resetPose")
assert(roomTick(c,t+300))
assert(c.roomTask)
release("Another movement is pending")
await pending
assert.equal(c.roomTask,null)
assert.match(messages.at(-1),/not confirmed/)
console.log("Passed natural commands, separation, pose readback, mirror view and stale-frame checks.")
