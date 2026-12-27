import assert from "node:assert/strict"
import {duplexConfig,simpleDirection} from "../../plugins/StudioVoice/stage.mjs"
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
console.log("Passed Gemini action, stale tool, condition and fallback tests.")
