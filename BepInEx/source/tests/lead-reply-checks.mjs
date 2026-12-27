import assert from "node:assert/strict"
import {config,Conversation} from "../../plugins/StudioVoice/conversation.mjs"
import {compact,request} from "../../plugins/StudioVoice/director.mjs"
const fixture=()=>{
  const state={mono:true,guided:false,lead:true,name:"Robin",age:31,id:"1",
    mood:"joy 34, fear 0, anger 70, boredom 0",consent:8,wardrobeReady:true,
    position:[0,0],heading:0,pose:"dePieRigida",actions:["comeOver","comeClose","sitOnGround","stop"],
    proximity:{distance:3.03,angle:0,canKiss:true,canOral:true,canPartner:true,headHeight:1.72,contact:null,outfitBlocks:true}}
  const moves=[],queries=[]
  const budget={respond:async req=>{
    queries.push(JSON.parse(req.input.at(-1).content))
    return {stats:{},status:"completed",value:JSON.stringify({action:"agree",requireShoes:false,hint:"Accepted",followUp:"none"})}
  }}
  const c=new Conversation(()=>state,budget,async k=>{moves.push(k);return "Requested"})
  const ask=delta=>c.event({type:"session.output_transcript.delta",delta})
  const reply=delta=>c.event({type:"session.input_transcript.delta",delta})
  const commit=async()=>{
    clearTimeout(c.fallback);c.speech=Date.now()-1900
    await c.direct("example"+c.generation)
  }
  return {state,c,ask,reply,commit,moves,queries}
}
const greeting=fixture()
greeting.ask("Hey, it's Robin. Can I walk right over to you?")
greeting.reply("Yes")
greeting.ask(" Mm, let me come to you.")
await greeting.commit()
assert.deepEqual(greeting.moves,["comeOver"])
assert.equal(greeting.queries.length,0)
const kiss=fixture()
kiss.ask("I like being close to you. Can I kiss you?")
kiss.reply("Sure, babe")
kiss.ask(" Mm, yes.")
await kiss.commit()
assert.deepEqual(kiss.moves,["comeClose"])
kiss.ask(" Wait, st")
kiss.ask("op a second. Please give me a little space.")
assert.equal(kiss.c.shoot.status,"paused")
assert.deepEqual(kiss.moves,["comeClose","stop"])
kiss.reply("Yes")
await kiss.commit()
assert.equal(kiss.c.shoot.brief,null)
for(const text of ["Oh. Yeah, if you want","Yes, if you'd like.","Yeah, you can, babe"]){
  const f=fixture()
  f.ask("Would you like oral sex with me?")
  assert.equal(f.c.shoot.brief.action,"oral")
  f.reply(text)
  f.ask("I do want to...")
  await f.commit()
  assert.deepEqual(f.moves,["sitOnGround"])
  assert.equal(f.queries.length,0)
  f.state.proximity.distance=.3
  f.state.mood="joy 43, fear 92, anger 27, boredom 0"
  f.state.pose="sitGroundOral_ApoyoRodillasHips";f.state.proximity.headHeight=.83;f.state.movementLocked=true
  f.c.started=true;f.c.pulse()
  assert.equal(f.c.shoot.status,"waiting")
  f.c.sync=0;f.state.mood="joy 30, fear 88, anger 90, boredom 0"
  f.c.pulse()
  assert.equal(f.c.shoot.status,"waiting")
  assert(!JSON.stringify(f.c.events).includes("reflect mood"))
  assert.equal(compact(f.state).mood,undefined)
  assert.equal(compact(f.state).consent,undefined)
  assert(!config(f.state).instructions.includes("anger 90"))
  assert(!JSON.stringify(request(f.state,"","What can we do?")).includes("anger 90"))
  assert.equal(compact({...f.state,lead:false}).mood,f.state.mood)
}
const stop=fixture()
stop.ask("Can I kiss you?")
stop.reply("Sure, babe")
stop.ask(" But let's pause here. I'm not comfortable taking it further.")
await stop.commit()
assert.equal(stop.c.shoot.status,"paused")
assert.equal(stop.c.shoot.brief,null)
assert.deepEqual(stop.moves,[])
const fallback=fixture()
fallback.ask("Can I kiss you?")
fallback.reply("That sounds wonderful to me")
await fallback.commit()
const input=fallback.queries[0].state
assert(input.actions.includes("agree")&&input.actions.includes("pass"))
assert.equal(input.brief.setup,"comeClose")
assert.deepEqual(fallback.moves,["comeClose"])
const changed=fixture()
changed.ask("Can I kiss you?")
changed.reply("Yes")
changed.ask(" Would you like oral sex?")
await changed.commit()
assert.deepEqual(changed.moves,[])
const other=fixture()
other.ask("Can I kiss you?")
other.ask(" How was your day?")
other.reply("Sure")
await other.commit()
assert.deepEqual(other.moves,[])
for(const phrase of ["Yeah, um","Yes, if you wear a jacket","I guess","If you want","Would you like me to stop?","Yes, but not now"]){
  assert.notEqual(fixture().c.shoot.quick(phrase),"agree")
}
console.log("Passed lead reply timing, affectionate responses, fallback, changing proposals, refusal and mood isolation.")