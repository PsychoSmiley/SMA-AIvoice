import assert from "node:assert/strict"
import {Conversation,immediateStop} from "../../plugins/StudioVoice/conversation.mjs"
import {sceneIntent,route,choose,sceneToken} from "../../plugins/StudioVoice/story.mjs"

const locations=["Back Alley","basic office","bright office","spacious interior office","executive office"]
for(const [i,name] of locations.entries()){
  assert.equal(route("Go to the "+name),"visitOffice"+i)
  assert.equal(route("switch to office "+i),"visitOffice"+i)
}
for(const [text,action] of [
  ["Use the massage table","spaTable"],["Change my character for the spa","spaChange"],
  ["Move on to the next spa phase","spaNext"],["Give one in-game tip of 7.50","spaTip"],
  ["Leave the job and return to the office","goOffice"],["Talk about modeling","careerTalk"]
])assert.equal(route(text),action,text)
for(const text of ["no tip","don't give her a tip","what happens if I tip her?","can you explain the tip?"])
  assert.equal(sceneIntent({mono:true,location:"spa",actions:["spaTip"]},text),undefined)
for(const text of ["Can you stop?","Don’t do that, stop.","stop"])assert(immediateStop(text))
assert.equal(choose({line:{waiting:true},actions:["reply9_0"],choices:{reply9_0:"Reply 1 · Wait"}},"choose Wait"),"reply9_0")

function fixture(data={},proposed="none"){
  const s={id:"stable",mono:true,age:25,name:"Guest",lead:true,actions:["stop","wave","comeOver","sitOnGround","comeClose","lean","turnAround","doggyA"],clothes:[],wardrobeReady:true,
    proximity:{distance:4,canOral:true,canPartner:true,canKiss:true},...data}
  const actions=[]
  const c=new Conversation(()=>s,{respond:async()=>({status:"completed",stats:{},value:JSON.stringify({action:proposed,followUp:"none",hint:"",requireShoes:false})})},async k=>{actions.push(k);return "OK"})
  const ask=delta=>c.event({type:"session.output_transcript.delta",delta})
  const answer=delta=>c.event({type:"session.input_transcript.delta",delta})
  const run=()=>{clearTimeout(c.fallback);c.speech=Date.now()-1900;return c.direct("simulated")}
  return {s,c,ask,answer,run,actions}
}
for(const words of ["Do you like floral prints?","Can I ask you a question about sex?","Can we talk about a kiss?",
  "Would you like a return ticket?","Can we talk about a clean background?",
  "Would you like me to walk you through my options?", "Should we walk back through that?",
  "Can we take a closer look?", "Could you come closer?"]){
  const f=fixture()
  f.ask(words)
  assert(!f.c.shoot.brief?.asked,words)
}
for(const question of ["Can I kiss you right now?", "Do you want me to kiss you now?"]){
  const f=fixture()
  f.ask(question)
  assert.equal(f.c.shoot.brief?.action,"kiss")
  assert.equal(f.c.shoot.brief?.asked,true)
}
const early=fixture()
early.answer("Yes")
early.ask("Can I come over?")
await early.run()
assert.deepEqual(early.actions,[])
const held=fixture()
held.ask("Can I come over?")
held.s.secondary=["TaparSenos.R"]
held.c.reactions.update(Date.now()-2000)
held.answer("Yes")
held.s.secondary=[]
await held.run()
assert.deepEqual(held.actions,[])
const guided={guided:true,lead:false,actions:["lookLeft","wave","mark_Desk","stop","alexOral"]}
const g=fixture(guided)
g.answer("Yes")
g.ask("I will stand by the desk.")
await g.run()
assert.deepEqual(g.actions,["lookLeft"])
const replacement=fixture(guided,"agree")
replacement.answer("That sounds wonderful")
replacement.c.shoot.suggest({key:"wave",text:"wave"},null,true)
await replacement.run()
assert.deepEqual(replacement.actions,[])
const wrong=fixture(guided,"alexOral")
wrong.answer("I was thinking about a kiss.")
await wrong.run()
assert.deepEqual(wrong.actions,[])
for(const text of ["Enough","No thanks","Not now","Leave me alone"]){
  const f=fixture(guided)
  f.c.alexMove={action:"alexNear"};f.answer(text);clearTimeout(f.c.fallback)
  assert.deepEqual(f.actions,["stop"])
}
for(const change of ["stage","client","timerId","amount"]){
  const f=fixture({lead:false,location:"spa",stage:"enPhase1",actions:["spaNext","spaTip","gameAmount"],goals:{spa:{client:1,timerId:1,seconds:4}}})
  f.answer(change==="amount"?"150":change==="timerId"?"Tip her":"Next phase")
  const before=sceneToken(f.s)
  f.s.goals.spa.seconds--
  assert.equal(sceneToken(f.s),before)
  if(change==="amount")f.s.amount={min:0,max:500,revision:1}
  else if(change==="stage")f.s.stage="enPhase2"
  else f.s.goals.spa[change]++
  await f.run()
  assert.deepEqual(f.actions,[],change)
}
const f=fixture()
f.c.shoot.tell("Retract me")
f.c.shoot.stop()
assert.equal(f.c.events.length,0)
console.log("Passed cross-scene, proposal, controller, held speech, delayed command and cue cancellation regressions.")
