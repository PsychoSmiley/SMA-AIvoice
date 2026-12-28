import assert from "node:assert/strict"
import {readFileSync,readdirSync} from "node:fs"
import {duplexConfig,simpleDirection,directionFor} from "../../plugins/StudioVoice/stage.mjs"
import {route} from "../../plugins/StudioVoice/story.mjs"
import {senses,remember} from "../../plugins/StudioVoice/senses.mjs"
import {demoState} from "../../plugins/StudioVoice/director.mjs"
import {Conversation,config} from "../../plugins/StudioVoice/conversation.mjs"

const state={...demoState}
const prompt=duplexConfig(state,config(state))
assert.equal(prompt.tools[0].name,"stage")
assert.equal(simpleDirection("Would you please sit down?"),"sitOnGround")
assert.equal(simpleDirection("Turn around."),"turnAround")
assert.equal(simpleDirection("Could you turn left?"),"turnLeft")
assert.equal(simpleDirection("Cross your arms, please."),"crossArms")
assert(!simpleDirection("Don't turn around."))
assert(!simpleDirection("Turn left or right?"))
for(const t of ["don't wave","if I say wave","wave or sit down","please wave, actually stop"])assert(!simpleDirection(t))
// The game loads registered scripts only.
const loader=readFileSync(new URL("../Mono/ManagedScript.cs",import.meta.url),"utf8").match(/Modules=\{([^}]*)\}/)[1]
assert.deepEqual(readdirSync(new URL("../../plugins/StudioVoice/",import.meta.url)).filter(f=>f.endsWith(".mjs")).map(f=>f.slice(0,-4)).sort(),loader.match(/[\w-]+/g).sort())
// Places and approach use what the room offers.
const office={actions:["comeOver","comeClose","approach","stepForward","mark_Desk_GoTo_Wall","mark_Desk_GoTo","mark_Desk_GoTo2"],proximity:{distance:3}}
for(const [t,k] of [["Walk to the desk.","mark_Desk_GoTo"],["You must use the action walking to walk to the desk. Walk to desk.","mark_Desk_GoTo"],
  ["Come over here.","comeOver"],["You need to move forwards.","stepForward"],["Can you come a bit closer?","comeOver"],["Walk to the window.",undefined],["Come over later and tell me",undefined]])
  assert.equal(directionFor(t,office),k,t)
assert.equal(directionFor("Come here",{...office,proximity:{distance:1.2}}),"comeClose")
const wait=ms=>new Promise(r=>setTimeout(r,ms))
const performed=[]
const c=new Conversation(()=>state,{respond:async()=>assert.fail("cross-provider request")},async action=>{
  performed.push(action);return "Movement confirmed"
})
c.gemini=true
const speak=text=>c.event({type:"session.input_transcript.delta",delta:text})
const act=(id,action,requireShoes=false)=>c.event({type:"session.delegation.created",delegation:{id,name:"stage",arguments:{action,requireShoes}}})
await act("check","none")
assert(c.events.at(-1).result.state.actions.includes("wave"))
speak("Can you wave?")
await act("one","wave")
await act("one","wave")
assert.deepEqual(performed,["wave"])
assert.match(c.events.at(-1).result.outcome,/confirmed/)
speak("Please sit down.")
await wait(1800)
await act("late","sitOnGround")
assert.deepEqual(performed,["wave","sitOnGround"])
speak("Wave with your shoes on")
state.shoes=false
await act("conditional","wave",true)
speak("Look left.")
state.actions=[]
await act("missing","lookLeft")
assert.deepEqual(performed,["wave","sitOnGround"])
assert(c.events.every(e=>e.type==="function_result"))
c.done=true
// Jobs: her scripted line reaches her until she has said it.
const scene={location:"spa",line:{npc:true,text:"Where should I focus on first?"},actions:[],choices:{}},spa={script:{say:"Where should I focus on first?",cue:"",at:Date.now(),heard:""}}
assert.match(senses(spa,scene),/^SAY "Where should I focus on first\?"\. You are the spa attendant/)
spa.script.heard=" So, where should I focus first?"
assert.match(senses(spa,scene),/^You said your line/)
assert.equal(senses({},{...scene,line:null}),"You are the spa attendant, he is your client")
for(const [t,k] of [["Um, can you use the action visit to uh photoshoot level six?","goShoot6"],["Let's begin a native interview.","startStory"],["Go to the hospital level 3","goHospital3"],["I heard the spa is nice",undefined]])assert.equal(route(t),k,t)
// Her own view states only what the game confirmed.
const body={pose:"dePieRigida",position:[0,0],proximity:{distance:3.1},actions:["removeTop","removeAccessory","putOnGlasses","mark_Desk_GoTo"],
  choices:{removeTop:"Remove Top (Henley Longsleeve.Largo)",removeAccessory:"Remove Accessory (Lace Choker)",putOnGlasses:"Restore Glasses (Big Round Glasses)",mark_Desk_GoTo:"Walk to Desk"}},her={}
assert.equal(senses(her,body),"Wearing top, lace choker. Taken off: glasses. Standing 3 m from him")
remember(her,"mark_Desk_GoTo","Walk to Desk","Walking to Desk_GoTo",body)
assert.match(senses(her,{...body,position:[.5,0]}),/Moving: Walk to Desk/)
assert.match(senses(her,{...body,position:[.5,0]},Date.now()+2500),/You have arrived. You are at the desk now/)
assert.match(senses(her,{...body,position:[.6,.1]},Date.now()+2600),/You are at the desk now/)
remember(her,"mark_Desk_GoTo","Walk to Desk","Walking to Desk_GoTo",body)
assert.match(senses(her,body,Date.now()+5000),/Could not get there: Walk to Desk/)
remember(her,"kneel","Kneel","Unavailable",body)
assert.match(senses(her,body),/Did not happen: Kneel/)
// A slow Gemini request must survive the local fallback, once.
const slowState={mono:true,id:"slow",name:"Dana",age:22,lead:true,clothes:["choker"],wardrobeReady:true,position:[0,0],heading:0,pose:"dePieRigida",
  actions:["sitOnGround","removeAccessory","stop"],choices:{sitOnGround:"Sit",removeAccessory:"Remove Accessory"},proximity:{distance:1.2,headHeight:1.68,contact:null}}
const slow=async(text,action)=>{
  const ran=[],s=new Conversation(()=>slowState,{respond:async()=>assert.fail("cross-provider request")},async k=>{ran.push(k);return "Movement confirmed"})
  s.gemini=true
  s.event({type:"session.input_transcript.delta",delta:text})
  await wait(2200)
  for(const id of ["first","again"])await s.event({type:"session.delegation.created",delegation:{id,name:"stage",arguments:{action,requireShoes:false}}})
  s.done=true
  assert.deepEqual(ran,[action],text)
}
// Speaker echo from a real session. Requests glued to her own words still count.
const heard=async(lines,expected,facts)=>{
  const ids=["removeGlasses","removeTop","turnAround","stop"],ran=[]
  const room={...slowState,...facts,actions:ids,choices:Object.fromEntries(ids.map(k=>[k,k]))}
  const s=new Conversation(()=>room,{respond:async()=>assert.fail("cross-provider request")},async k=>{ran.push(k);return "Movement confirmed"})
  s.gemini=true
  for(const [who,delta,pause=0] of lines){
    if(who==="tool")await s.event({type:"session.delegation.created",delegation:{id:"t"+ran.length,name:"stage",arguments:{action:delta,requireShoes:false}}})
    else s.event({type:"session."+(who==="her"?"output":"input")+"_transcript.delta",delta})
    await wait(pause)
  }
  await wait(2200);s.done=true
  assert.deepEqual(ran,expected,lines.map(x=>x[1]).join(" / "))
}
await Promise.all([
  heard([["her","So just a moment to get out of this...",900],["him","Just a moment to get out of this.",900],["him"," Can you remove your glasses?"]],["removeGlasses"]),
  heard([["her","Now that we're this close, do you want me to take",500],["him","Now that we're this close, do you want me to take off your skirt too?",900],["him"," Please first remove your glasses."]],["removeGlasses"]),
  heard([["her","Want me to turn around? Okay.",1500],["him","Okay."]],[]),
  heard([["her","Would you mind if I took this top off?",900],["him","Yes.",600],["him"," Would you mind if I took this top off?"]],["removeTop"]),
  // Duplex stayed silent. The text model picks once, and a later duplicate request does nothing.
  (async()=>{
    const ran=[],asked=[],s=new Conversation(()=>slowState,{respond:async body=>{
      asked.push(body.model);await wait(200)
      return {status:"completed",stats:{},value:JSON.stringify({action:/neck/.test(JSON.parse(body.input[1].content).latest)?"removeAccessory":"none",followUp:"none",requireShoes:false,hint:""})}
    }},async k=>{ran.push(k);return "Removed"})
    s.gemini=true
    s.event({type:"session.input_transcript.delta",delta:"Get rid of that thing on your neck."})
    await wait(3000)
    await s.event({type:"session.delegation.created",delegation:{id:"dup",name:"stage",arguments:{action:"removeAccessory",requireShoes:false}}})
    assert.deepEqual(ran,["removeAccessory"])
    s.event({type:"session.input_transcript.delta",delta:"I love that you came with me today, give me a second."})
    await wait(3000);s.done=true
    assert.deepEqual(ran,["removeAccessory"]);assert.deepEqual([...new Set(asked)],["gemini-3.5-flash-lite"])
  })(),
  // A request made while she walks waits for her arrival.
  (async()=>{
    const all=["comeOver","approach","stepBack","removeGlasses","stop"],ran=[]
    let free=true
    const s=new Conversation(()=>({...slowState,actions:free?all:["stop"],choices:Object.fromEntries((free?all:["stop"]).map(k=>[k,k])),proximity:{distance:3,headHeight:1.68,contact:null}}),
      {respond:async()=>assert.fail("local request")},async k=>{ran.push(k);if(k==="comeOver"){free=false;setTimeout(()=>free=true,4000)}return "Started"})
    s.gemini=true
    s.event({type:"session.input_transcript.delta",delta:"Come over here."})
    await wait(2300);assert.deepEqual(ran,["comeOver"])
    s.event({type:"session.input_transcript.delta",delta:"Take off your glasses."})
    await wait(2000);assert.deepEqual(ran,["comeOver"])
    await wait(2800);s.done=true;assert.deepEqual(ran,["comeOver","removeGlasses"])
  })(),
  // Live 1 receives cues as text and hears that a finished action is done.
  (async()=>{
    const ran=[],s=new Conversation(()=>slowState,{respond:async()=>assert.fail("no backup needed")},async k=>{ran.push(k);return "Movement confirmed"})
    s.gemini=s.turns=true
    s.append("Ask him about the first shot.",null,"commentary");s.append("Private fact.")
    assert.deepEqual(s.events.splice(0),[{type:"session.input_text",text:"[cue] Ask him about the first shot."}])
    s.event({type:"session.input_transcript.delta",delta:"Sit down."})
    await wait(2300);assert.deepEqual(ran,["sitOnGround"])
    await s.event({type:"session.delegation.created",delegation:{id:"late",name:"stage",arguments:{action:"sitOnGround",requireShoes:false}}})
    s.done=true;assert.deepEqual(ran,["sitOnGround"]);assert.match(s.events.at(-1).result.outcome,/^Already done: Sit/)
    assert.match(duplexConfig(slowState,{instructions:""},true,true).instructions,/\[cue\]/);assert.doesNotMatch(duplexConfig(slowState,{instructions:""}).instructions,/\[cue\]/)
  })(),
  ...[true,false].map(proactive=>heard([["him","Yeah, go ahead.",2400],["tool","removeTop"]],["removeTop"],{proactive})),
  slow("Come and sit over there for me.","sitOnGround"),
  slow("Take off your lace choker for me.","removeAccessory")])
console.log("Passed Gemini action, stale tool, condition and fallback tests.")
