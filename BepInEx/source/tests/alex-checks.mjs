import assert from "node:assert/strict"
import {alexIntent,locationIdea,alexTopic} from "../../plugins/StudioVoice/alex.mjs"
import {Conversation} from "../../plugins/StudioVoice/conversation.mjs"
const inputs=[]
const state={guided:true,mono:true,alex:{serial:0},id:"1",name:"Dede",age:22,position:[0,0],heading:180,
  face:true,yaw:0,pitch:0,actions:["lookLeft","turnRight","stepLeft","handWaist","mark_Desk_GoTo","mark_Desk_GoTo_Wall","alexLeft","alexKissFace","alexCaressFace","alexOral","alexPartner","stop"],choices:{}}
const build=()=>new Conversation(()=>state,{respond:async()=>{throw Error("unexpected request")}},async key=>{inputs.push(key);return "Alex started moving."})
const say=async(c,t)=>{c.current=t;c.generation++;c.speech=Date.now()-1900;await c.direct("example")}
const a=build()
await say(a,"Can you move yourself around?")
assert.equal(inputs.pop(),"alexLeft")
assert(a.shoot.paused)
await say(a,"Can you... kiss my face")
assert.equal(inputs.pop(),"alexKissFace")
await say(a,"Yes, please")
assert.equal(inputs.length,0)
await say(a,"Can you caress my face?")
assert.equal(inputs.pop(),"alexCaressFace")
for(const t of ["no","not now","can you explain oral sex","don't kiss me","what if we have sex","yes"])assert.equal(alexIntent(t),null)
assert.equal(alexIntent("Let me give you a blowjob"),"alexOral")
assert.equal(alexIntent("Let's have sex"),"alexPartner")
assert.equal(locationIdea("don't go to the desk",state.actions),null)
const cancelling=build()
await say(cancelling,"Can you kiss my cheek?")
state.alex.action="alexKissFace"
await say(cancelling,"Back off.")
assert.equal(inputs.pop(),"stop")
assert.equal(inputs.pop(),"alexKissFace")
state.alex.action=null
const b=build()
await say(b,"I can goes to the wall if you want")
assert.equal(b.shoot.brief.action,"mark_Desk_GoTo_Wall")
await say(b,"Yes")
assert.equal(inputs.pop(),"mark_Desk_GoTo_Wall")
const d=build()
d.event({type:"session.output_transcript.delta",delta:"Rest your right hand on your waist."})
await say(d,"Okay")
assert.equal(inputs.pop(),"handWaist")
const desk=build()
await say(desk,"How about I do something on the desk?")
assert.equal(desk.shoot.brief.action,"mark_Desk_GoTo")
await say(desk,"Beside it")
assert.equal(inputs.pop(),"mark_Desk_GoTo")
const alternate=build()
assert.equal(alternate.shoot.quick("Um, no, I want something more spicy"),"bold")
state.line={revision:1,npc:true,text:"Do not quote me",waiting:false}
const e=build()
e.shoot.tick(Date.now())
assert(!JSON.stringify(e.events).includes("Do not quote me"))
for(const [phrase,key] of [
  ["Please turn to face me","alexFace"],["Alex, move back","alexBack"],
  ["Give me a little space","alexBack"],["Peux-tu reculer un peu ?","alexBack"],
  ["Approche-toi, s’il te plaît","alexNear"],["Regarde-moi","alexFace"],
  ["If I say step back",""],["I don't want you to kiss me",""],["Could you move closer or turn around?",""]
])assert.equal(alexIntent(phrase),key||null,phrase)
for(const text of ["Don’t move toward the desk","Shouldn’t I stand near the wall?","Stand by the desk or the wall","Explain how to move to the desk"])
  assert.equal(locationIdea(text,state.actions),null,text)
for(const text of ["step away","move back","face me","regarde-moi","walk to your right"])
  assert(alexTopic(text),text)
console.log("Passed Alex movement, actor ownership, repeat, proposal and location regressions.")
