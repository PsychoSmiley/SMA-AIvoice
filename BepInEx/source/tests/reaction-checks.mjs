import assert from "node:assert/strict"
import {Conversation} from "../../plugins/StudioVoice/conversation.mjs"
import {compact} from "../../plugins/StudioVoice/director.mjs"
const s={id:"test",name:"Guest",lead:true,mono:true,actions:["stop","comeOver","resetPose"],secondary:[],
  mood:"joy 34, fear 0, anger 10, boredom 0",proximity:{distance:4,contact:null}}
const moves=[]
const c=new Conversation(()=>s,null,async k=>{moves.push(k);return "OK"})
c.started=true
const now=Date.now()
assert.equal(c.shoot.brief.action,"comeOver")
s.proximity.distance=.3;s.mood="joy 0, fear 93, anger 100, boredom 0"
c.reactions.update(now)
c.reactions.update(now+2500)
assert.equal(c.reactions.held,false)
assert.equal(c.shoot.status,"offered")
assert.equal(compact(s).expression.tone,"angry")
s.secondary=["MirarAtrasAbajo.L","TaparSenos.R"]
assert.equal(compact(s).expression.covering,"chest")
assert.equal(compact({...s,directedCover:"TaparSenos.R"}).expression.covering,null)
assert.equal(compact({...s,directedCover:"TaparSenos.L"}).expression.covering,"chest")
c.reactions.update(now+2700)
c.reactions.update(now+3000)
assert(c.reactions.held)
assert.equal(c.shoot.brief,null)
assert.equal(c.events.filter(e=>e.type==="session.commentary.append").length,1)
c.current="Yes";c.generation++;c.speech=now-2300;await c.direct("example")
assert.deepEqual(moves,[])
s.secondary=[];s.proximity.handTouch="arm"
c.reactions.update(now+6000)
assert(c.reactions.held)
s.proximity.handTouch=null;s.mood="joy 30, fear 0, anger 0, boredom 0"
c.reactions.update(now+7000)
assert(!c.reactions.held)
assert.equal(c.shoot.status,"paused")
assert.equal(c.shoot.brief,null)
s.mood="joy 0, fear 97, anger 40, boredom 0";s.proximity.handTouch="arm"
c.reactions.update(now+8000)
assert(!c.reactions.held)
c.reactions.update(now+8800)
assert(c.reactions.held)
// A positive cover must not become a refusal when a short-lived trigger expires.
const t={...s,mood:"joy 92, anger 0, fear 0",secondary:[],proximity:{distance:4},actions:["comeOver","wave","lookLeft","goMirror","stop"]}
const calls=[]
const d=new Conversation(()=>t,{respond:async()=>({status:"completed",stats:{},value:JSON.stringify({action:"wave",followUp:"lookLeft",hint:"done",requireShoes:false})})},async k=>{
  calls.push(k)
  if(k==="wave")setTimeout(()=>{t.secondary=["TaparSenos.R"];t.coverCause="positive";d.reactions.update(Date.now())},60)
  return "Hand gesture started"
})
d.current="Wave then look left";d.speech=Date.now()-1900;d.generation++
await d.direct("two-step")
assert.deepEqual(calls,["wave"])
assert(!d.events.some(x=>x.content.includes("gameResult")))
t.mood="joy 0, anger 94, fear 0";t.coverCause=null
d.reactions.update(Date.now()+2500)
assert(!d.reactions.withdrawn)
t.secondary=[];t.mood="joy 92, anger 0, fear 0"
d.reactions.update(Date.now()+3300)
assert(!d.reactions.held)
const f=new Conversation(()=>t,null,async k=>calls.push(k))
t.secondary=["TaparSenos.R"];t.coverCause="positive"
f.reactions.update(now)
t.secondary=[];t.coverCause=null
f.reactions.update(now+2500)
assert.equal(f.shoot.status,"offered")
assert.equal(f.shoot.declined.size,0)
t.secondary=["TaparSenos.R"];t.coverCause="negative"
f.reactions.update(now+2550)
f.current="Go to the mirror";f.speech=Date.now()-1800;f.generation++
await f.direct("mirror")
assert(!calls.includes("goMirror"))
t.proximity.contact="kiss";f.reactions.update(now+3000)
t.proximity.contact=null;f.reactions.update(now+3600)
assert(f.events.some(e=>e.content.includes("kiss contact")))
assert(f.events.some(e=>e.content.includes("Contact ended")))
t.secondary=[];t.coverCause=null;t.mood="joy 0, fear 0, anger 99"
const g=new Conversation(()=>t,null,async()=>{})
g.started=true;g.last=0;g.shoot.due=0;g.pulse()
assert.equal(g.shoot.brief,null)
// A whole contact may begin and end inside a modesty hold. An old proposal cannot survive it.
const scene={...t,mood:"joy 92, anger 0, fear 0",secondary:[],proximity:{distance:4,contact:null}}
const during=new Conversation(()=>scene,null,async k=>calls.push(k))
during.shoot.hear("Can I come closer?")
scene.secondary=["TaparSenos.R"];scene.coverCause="positive"
during.reactions.update(now)
assert.equal(during.shoot.brief.action,"comeOver")
scene.proximity.contact="kiss"
during.reactions.update(now+250)
assert.equal(during.shoot.status,"contact")
assert.equal(during.shoot.brief,null)
scene.proximity.contact=null
during.reactions.update(now+500)
scene.secondary=[];scene.coverCause=null
during.reactions.update(now+1200)
assert.equal(during.shoot.status,"rest")
assert(!during.shoot.declined.size)
assert.equal(during.events.filter(e=>e.content.includes("Contact ended")).length,1)
scene.secondary=["TaparSenos.R"];scene.coverCause="positive"
during.reactions.update(now+1300)
scene.coverCause="negative"
during.reactions.update(now+1500)
assert.equal(during.shoot.status,"paused")
assert(during.reactions.withdrawn)
scene.secondary=[];scene.coverCause=null;scene.proximity.handTouch="arm"
during.reactions.update(now+5000)
assert(during.reactions.held)
scene.proximity.handTouch=null
during.reactions.update(now+5100)
assert(!during.reactions.held)
assert.equal(during.shoot.status,"paused")
console.log("Passed distance, cover, stale agreement, touch and release.")
