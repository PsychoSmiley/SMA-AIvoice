import assert from "node:assert/strict"
import {Conversation} from "../../plugins/StudioVoice/conversation.mjs"

const s={mono:true,id:"guest",name:"Dana",age:22,lead:true,proactive:true,
  clothes:["shirt","bottoms"],wardrobeReady:true,mood:"joy 60, anger 0, fear 0",traits:"shy",
  actions:["comeOver","handWaist","lookLeft","removeTop","removeBottom","sitOnGround","stop","stand"],
  position:[0,0],heading:0,pose:"dePieRigida",
  proximity:{distance:5.86,angle:0,controls:true,canOral:true,headHeight:1.68,contact:null,outfitBlocks:true}}
const log=[],moves=[]
const c=new Conversation(()=>s,null,async k=>{moves.push(k);return "Requested"})
c.trace={note:(...v)=>log.push(v)}
const a=c.shoot,now=Date.now()
a.tick(now)
assert.deepEqual(moves,["comeOver"])
s.proximity.distance=1.24
a.tick(now+4900)
a.tick(now+9500)
assert.equal(a.brief.action,"removeTop")
a.hear("Is it alright if I take off my shirt?")
a.tick(now+16000)
assert.deepEqual(moves,["comeOver","handWaist"])
a.tick(now+16600)
assert.equal(moves.length,2)
const after={...s,clothes:["bottoms"],actions:s.actions.filter(x=>x!=="removeTop")}
c.apply=async k=>{moves.push(k);if(k==="removeTop")c.scene=()=>after;return k==="removeTop"?"Removed shirt":"Requested"}
await a.handle("agree")
assert.equal(a.status,"changed")
a.tick(now+25000)
assert.equal(a.brief.action,"oral")
a.hear("Would you like oral?")
await a.handle("agree")
after.pose="sitGroundOral_ApoyoRodillasHips";s.proximity.headHeight=.83;after.movementLocked=true
a.tick(now+26000)
assert.equal(a.status,"waiting")
c.reactions.update(now+26000)
after.mood="joy 40, anger 41, fear 0"
c.reactions.update(now+27000)
c.reactions.update(now+30000)
a.tick(now+40000);a.tick(now+60000)
assert.equal(log.filter(([k])=>k==="Waiting for player").length,1)
assert(!c.events.some(e=>e.content.includes("uneasy")))
a.hear("I need a little space.")
a.tick(now+90000)
assert.equal(a.status,"paused")
assert.deepEqual(moves,["comeOver","handWaist","removeTop","sitOnGround"])
const room={...s,proximity:{...s.proximity,distance:5.86,headHeight:1.68}}
const starts=[]
const live=new Conversation(()=>room,null,async k=>{starts.push(k);return "Requested"})
live.pendingOutfit={key:"removeTop"}
live.shoot.tick(now)
assert.deepEqual(starts,[])
live.pendingOutfit=null
live.shoot.tick(now+100)
assert.deepEqual(starts,["comeOver"])
room.proximity.distance=1.2
live.shoot.tick(now+3000)
live.playingUntil=now+12000
live.shoot.tick(now+9500)
assert.equal(live.shoot.brief,null)
room.proximity.handTouch="arm"
live.shoot.tick(now+13000)
assert.equal(live.shoot.brief,null)
room.proximity.handTouch=null
live.shoot.tick(now+14000)
assert.equal(live.shoot.brief.action,"removeTop")
live.shoot.hear("Can I take my shirt off?")
live.playingUntil=now+22000
live.shoot.tick(now+21000)
assert.deepEqual(starts,["comeOver"])
live.shoot.tick(now+100000)
assert.deepEqual(starts,["comeOver"])
assert.equal(live.shoot.status,"paused")
console.log("Passed proactive approach, idle gesture, wardrobe confirmation, delayed guidance and withdrawal.")
