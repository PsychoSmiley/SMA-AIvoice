import assert from "node:assert/strict"
import {route,choose,storyCue,optionsCue,clarificationCue,StoryGuide} from "../../plugins/StudioVoice/story.mjs"
import {Conversation,config} from "../../plugins/StudioVoice/conversation.mjs"
const sleep=ms=>new Promise(r=>setTimeout(r,ms))
for(const [request,id] of [
  ["Go to the hospital","goHospital"],["Take me to the hospital level two","goHospital2"],
  ["Office","goOffice"],["Start story mode","startStory"],["let’s go to the spa","goSpa"],
  ["What brings you here today?","symptoms"],["Give my diagnosis","diagnose"],
  ["relax your hands","releasePose"],["What are my choices?","help"],["va à l'hôpital","goHospital"],
  ["What should I say?","help"],["Can you give me a hint?","help"]
])assert.equal(route(request),id,request)
assert.equal(route("never go to the hospital"),undefined)
for(const text of ["Yeah, I'm the doctor. So leave the job and return to the office",
   "Do the action available and leave the job and return to the office.",
   "Please leave the job", "Take me back to the office", "Can you go back to the office?"])
  assert.equal(route(text),"goOffice",text)
for(const text of ["Don't leave the job and return to the office", "Explain how to leave the job",
   "If I say leave the job and return to the office", "I was thinking about the office"])
  assert.notEqual(route(text),"goOffice",text)
assert.equal(route("Open mouth for examination"),"openMouth")
assert.equal(route("Finish the mouth check"),"closeMouth")
assert.equal(route("Show actions"),"help")
const greeting="Good morning, doctor. May I sit down?"
const state={id:"guest",mono:true,lead:false,location:"hospital",age:22,name:"Dana",line:{revision:7,waiting:true,npc:true,text:greeting},stage:"introduciendo",
  actions:["reply7_0","reply7_3","goOffice"],choices:{reply7_0:"Reply 1 · Please take a seat.",reply7_3:"Reply 2 · You're healthy."}}
assert.equal(choose(state,"Second"),"reply7_3")
assert.equal(choose(state,"the first response"),"reply7_0")
assert.equal(choose(state,"You’re healthy"),"reply7_3")
assert.equal(choose(state,"option 7"),"invalid")
assert.equal(choose(state,"Sure, make yourself comfortable."),undefined)
assert.equal(choose(state,"I have a second question."),undefined)
assert.equal(choose(state,"Maybe, I'm not sure."),undefined)
assert.equal(choose(state,""),undefined)
assert(storyCue(state).includes(greeting))
for(const cue of [storyCue(state),optionsCue(state),clarificationCue(state)]){
  assert.doesNotMatch(cue,/take a seat|you're healthy|reply7_|number|ordinal|read (all|the) (choices|replies)/i)
}
for(const line of [{...state.line,npc:false},{...state.line,text:"..."},{...state.line,text:" … "},{waiting:true}])
  assert.equal(storyCue({...state,line}),null)
const wheel={line:null,actions:["stop","menu-12_9","menu-12_34","back","accept"],choices:{"menu-12_9":"Table","menu-12_34":"Desk"}}
assert.equal(choose(wheel,"number two"),"menu-12_34")
assert.equal(choose(wheel,"desk"),"menu-12_34")
assert.equal(choose(wheel,"confirm selection"),"accept")
assert.equal(choose(wheel,"go back"),"back")
assert.equal(choose({...wheel,choices:{"menu-12_9":"Desk","menu-12_34":"Desk"}},"Desk"),"invalid")
assert.equal(storyCue(wheel),null)
assert.doesNotMatch(optionsCue(wheel),/Table|Desk|menu-12_/)
assert(!config(state).instructions.includes("photographer"))
assert(!config(state).instructions.includes("spa worker"))
assert.doesNotMatch(config(state).instructions,/reply7_|Please take a seat|You're healthy|Reply \d+/i)
assert.doesNotMatch(config({...state,line:{...state.line,npc:false,text:"This is my private line."}}).instructions,/private line/)
assert(config({...state,location:"spa"}).instructions.includes("three timed phases"))
assert(!config({...state,location:"spa"}).instructions.includes("trainee doctor"))
assert(config({...state,location:"photoshoot"}).instructions.includes("photo studio"))
// The subtitle and response callbacks can arrive in either one or two polls.
for(const split of [true,false]){
  const guide=new StoryGuide(),heard=[]
  const listener={append:(line,id,type)=>{assert.equal(type,"commentary");heard.push(line)}}
  const tick=s=>guide.update(listener,s,Date.now())
  if(split)tick({...state,line:{...state.line,revision:6,waiting:false},actions:["goOffice"]})
  tick(state);tick(state)
  assert.deepEqual(heard,[storyCue(state)])
  tick({...state,line:{npc:false,revision:8,text:"Please take a seat."}})
  assert.equal(heard.length,1)
  tick({...state,line:{npc:true,revision:9,text:"Thank you."}})
  assert.equal(heard.length,2)
  assert(heard[1].includes("Thank you."))
  // Another exchange may have ended between two polls, even with identical text.
  tick({...state,line:{npc:true,revision:12,text:"Thank you.",waiting:true}})
  assert.equal(heard.length,3)
}
const spa={...state,location:"spa",stage:"enPhase1",goals:{spa:{client:1}},line:{npc:true,revision:9,waiting:true,text:"Where should I focus today?"},
  actions:["reply9_0","reply9_5","goOffice"],choices:{reply9_0:"Reply 1 · My lower back.",reply9_5:"Reply 2 · Both shoulders."}}
const guide=new StoryGuide(),asked=[]
for(const client of [1,1,2,2])
  guide.update({append:m=>asked.push(m)},{...spa,goals:{spa:{client}}},Date.now())
assert.deepEqual(asked,[storyCue(spa),storyCue(spa)])
const phase={...spa,line:null,actions:["spaNext"]}
const listening={speech:100,current:"Thank you",append:m=>asked.push(m)}
guide.update(listening,phase,1200)
assert.equal(asked.length,2)
guide.update(listening,phase,13000)
guide.update(listening,phase,13050)
assert.equal(asked.length,3)
assert.equal(asked[2],storyCue(phase))

// Mock only the remote decision. Exercise real turn capture, local matching,
// request construction, review, stale checks and dispatch without a connection.
async function exchange(scene,words,proposed,mutate){
  const sent=[],requests=[]
  const c=new Conversation(()=>scene,{respond:async request=>{
    requests.push(JSON.stringify(request.input.at(-1)))
    mutate?.(scene)
    return {status:"completed",stats:{},value:JSON.stringify({action:proposed,followUp:"none",requireShoes:false,hint:""})}
  }},async action=>{sent.push(action);return "Game accepted reply."})
  c.started=true
  c.pulse();c.pulse()
  assert.deepEqual(sent,[])
  assert.deepEqual(requests,[])
  assert.equal(c.events.filter(e=>e.type==="session.commentary.append").length,1)
  c.event({type:"session.input_transcript.delta",delta:words})
  clearTimeout(c.fallback);c.speech=Date.now()-1900
  await c.direct("mock")
  const spoken=c.events.filter(e=>e.type==="session.commentary.append").map(e=>e.content)
  assert.doesNotMatch(spoken.join("\n"),/reply\d+_|Please take a seat|You're healthy|Both shoulders|My lower back|Reply \d+/i)
  return {sent,requests,spoken}
}
const exam={...state,line:{...state.line,text:"I've been waiting to see you."},
  choices:{reply7_0:"Reply 1 · Tell me about your symptoms.",reply7_3:"Reply 2 · I have your diagnosis."}}
const [answer,help,ambiguous,changed,exact,ordinal,question,invalid]=await Promise.all([
  exchange(spa,"It's mostly the tension up by my neck and shoulders.","reply9_5"),
  exchange(state,"What should I say?","reply7_0"),
  exchange(state,"Well, I'm not really sure.","none"),
  exchange(structuredClone(state),"Go right ahead and have a seat.","reply7_0",s=>{s.line.revision++}),
  exchange(spa,"Both shoulders.","none"),
  exchange(state,"Take the first reply.","none"),
  exchange(exam,"What brings you here today?","reply7_0"),
  exchange(state,"Go ahead.","reply7_5")
])
assert.deepEqual(answer.sent,["reply9_5"])
assert.equal(answer.requests.length,1)
for(const detail of ["tension up by my neck","My lower back","Both shoulders","reply9_5"])
  assert(answer.requests[0].includes(detail),detail)
for(const result of [help,ambiguous,changed,invalid])assert.deepEqual(result.sent,[])
assert.equal(help.spoken.length,2)
assert.equal(ambiguous.spoken.at(-1),clarificationCue(state))
assert.equal(invalid.spoken.at(-1),clarificationCue(state))
assert.equal(ambiguous.requests.length,1)
assert.equal(changed.requests.length,1)
assert.deepEqual(question.sent,["reply7_0"])
assert.equal(question.requests.length,1)
assert.doesNotMatch(question.requests[0],/goOffice/)
assert.deepEqual(exact.sent,["reply9_5"])
assert.deepEqual(ordinal.sent,["reply7_0"])
for(const result of [help,exact,ordinal])assert.deepEqual(result.requests,[])

// Starting a conversation is separate from answering the person who greets us.
const office={id:"meeting",name:"Guest",mono:true,location:"studio",actions:["stop","greet"]}
const moves=[],requests=[]
const meeting=new Conversation(()=>office,{respond:async request=>{
  requests.push(request)
  return {status:"completed",stats:{},value:JSON.stringify({action:"reply12_4",followUp:"none",requireShoes:false,hint:""})}
}},async action=>{
  moves.push(action)
  if(action==="greet")Object.assign(office,{
    line:{revision:12,npc:true,waiting:true,text:"Hi, I'm here for the interview."},
    actions:["stop","reply12_1","reply12_4"],
    choices:{reply12_1:"Reply 1 · Nice to meet you.",reply12_4:"Reply 2 · You're early!"}
  })
  return "OK"
})
async function tellMeeting(delta){
  meeting.event({type:"session.input_transcript.delta",delta})
  clearTimeout(meeting.fallback);meeting.speech=Date.now()-1900
  await meeting.direct("office"+meeting.generation)
}
meeting.started=true
await tellMeeting("Hello.")
meeting.pulse();meeting.pulse()
assert.deepEqual(moves,["greet"])
assert.equal(requests.length,0)
assert.equal(meeting.events.filter(e=>e.content.includes("here for the interview")).length,1)
assert(!meeting.events.some(e=>/nice to meet you|you're early/i.test(e.content)))
await tellMeeting("Wow, you showed up ahead of schedule!")
assert.equal(requests.length,1)
assert.deepEqual(moves,["greet","reply12_4"])

// Spoken answers can overlap the NPC line, but cannot select a later question.
async function overlap(replyTo){
  const scene={...state,line:{npc:true,revision:6,replyTo:6,waiting:false,text:greeting},actions:[],choices:{}}
  const actions=[]
  const c=new Conversation(()=>scene,{respond:async()=>{throw Error("unexpected planner request")}},async k=>{actions.push(k);return "OK"})
  c.event({type:"session.input_transcript.delta",delta:"Please take a seat."})
  clearTimeout(c.fallback);c.speech=Date.now()-1900
  setTimeout(()=>Object.assign(scene,state,{line:{...state.line,replyTo}}),290)
  await c.direct("overlap")
  return actions
}
assert.deepEqual(await overlap(6),["reply7_0"])
assert.deepEqual(await overlap(5),[])
const noPrompt={...state,stage:"seleccionandoExamen",line:{revision:10,text:"",npc:false,waiting:true,replyTo:0}}
const spoken=[]
const guideWithoutLine=new StoryGuide()
for(let i=0;i<3;i++)guideWithoutLine.update({append:m=>spoken.push(m)},noPrompt,Date.now())
assert.equal(spoken.length,1)
assert.match(spoken[0],/doctor/)
assert.doesNotMatch(spoken[0],/choice|reply|menu|option|number/i)

// The hospital can present six tones for the same routine exam. No numeric
// prompt or model call should be needed to say what the visit is for.
const checkup={...state,stage:"seleccionandoExamen",goals:{level:1},line:{revision:13,waiting:true,text:"",npc:false},
  actions:["stop","goOffice","reply13_0","reply13_1","reply13_2","reply13_3","reply13_4","reply13_5"],
  choices:{goOffice:"Leave the job and return to the office",reply13_0:"First visit, general check-up.",reply13_1:"Simple assessment, that's it.",
    reply13_2:"Complete checkup, simple and straightforward.",reply13_3:"Standard exam, that's it.",
    reply13_4:"Routine check, looking good.",reply13_5:"Routine check, I'll try."}}
assert.equal(choose(checkup,"Just a routine check-up today."),"reply13_0")
assert.equal(choose(checkup,"I don't want a check-up"),undefined)
assert.equal(choose(checkup,"I'm the doctor"),undefined)
assert.equal(choose({...checkup,goals:{level:2}},"Just a routine check-up today."),undefined)
assert.equal(choose({...checkup,choices:{...checkup.choices,reply13_1:"Go back"}},"Just a routine check-up today."),undefined)
assert.match(clarificationCue(checkup),/routine check-up/)
const exits=[]
const returning=new Conversation(()=>checkup,{respond:async()=>{throw Error("Exit must be local")}},async k=>{exits.push(k);return "Travel started."})
returning.event({type:"session.input_transcript.delta",delta:"Yeah, I'm the doctor. So "})
returning.event({type:"session.input_transcript.delta",delta:"leave the job and return to the office"})
clearTimeout(returning.fallback);returning.speech=Date.now()-1900
await returning.direct("return")
assert.deepEqual(exits,["goOffice"])

const history=[]
const c=new Conversation(()=>state,{respond:async()=>{throw Error("Unexpected paid route")}},async action=>{history.push(action);return "OK"})
const say=delta=>c.event({type:"session.input_transcript.delta",delta})
say("Option one.")
state.line.revision=8;state.actions=["reply8_0"];state.choices={reply8_0:"Reply 1 · Changed"}
c.speech-=1600;clearTimeout(c.fallback);await c.direct("stale")
assert.deepEqual(history,[])
state.location="studio";state.line=null;state.actions=["goHospital"]
say("Go to the hospital.")
await sleep(1350)
assert.deepEqual(history,["goHospital"])
console.log("Passed natural dialogue, private replies, character cues, optional ordinals, stale replies and local travel.")
