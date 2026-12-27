import assert from "node:assert/strict"
import {request,review,demoState} from "../../plugins/StudioVoice/director.mjs"
import {config,parseCue,Conversation,immediateStop} from "../../plugins/StudioVoice/conversation.mjs"
const state={...demoState}
const config1=config(state)
assert.equal(config1.model,"gpt-live-1.2")
assert.equal(config1.delegation.type,"client")
assert(!("prompt_cache_key" in config1))
const a=request(state,"","sit"),b=request({...state,clothes:[]},"past","stand")
assert.deepEqual(a.input[0],b.input[0])
assert.deepEqual(a.text,b.text)
assert(a.input[0].content[0].prompt_cache_breakpoint)
const result=(action,requireShoes=false)=>({status:"completed",value:JSON.stringify({action,requireShoes,hint:"OK"})})
assert.equal(review(result("sitOnGround",true),state).action,"sitOnGround")
assert.equal(review(result("sitOnGround",true),{...state,shoes:false}).action,"none")
assert.equal(review(result("follow_user"),state).action,"none")
assert.equal(review(result("peace"),{...state,actions:[]}).action,"none")
assert.equal(review({status:"incomplete",value:"{}"},state).action,"none")
assert.equal(parseCue(" Glance left!"),"lookLeft")
assert.equal(parseCue("I can't step left"),null)
assert.equal(parseCue("V confirmed."),"verified")
let saved=0,commands=[]
const c=new Conversation(()=>state,{respond:async()=>({stats:{},...result("peace")})},
  async a=>{commands.push(a);return "Hand gesture started"},()=>++saved)
c.current="make a peace sign";c.generation=1;c.speech=Date.now()-1000
await c.direct("example")
assert.deepEqual(commands,["peace"])
assert(c.handMode)
c.lastCue=0;c.cue="V confirmed"
await c.move()
assert.equal(saved,1)
await c.direct("duplicate")
assert.deepEqual(commands,["peace"])
state.id="new";c.cue="step right";await c.move()
assert.equal(c.live(),false);assert.equal(commands.length,1)
assert(immediateStop("stop"))
assert(immediateStop("No, please wait"))
assert(!immediateStop("When you see a card, stop"))
assert(!immediateStop("Don't stop talking"))
const dynamic={...demoState,actions:["g123ABC"],choices:{g123ABC:"Chair"}}
assert.equal(review(result("g123ABC"),dynamic).action,"g123ABC")
assert.equal(review(result("g123ABC"),{...dynamic,actions:[]}).action,"none")
console.log("Passed prompts, actor state, stop, movement, hand and speaker role checks.")
