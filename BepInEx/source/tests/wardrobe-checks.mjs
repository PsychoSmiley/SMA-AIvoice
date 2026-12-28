import assert from "node:assert/strict"
import {clothingIntent,ambiguousClothes} from "../../plugins/StudioVoice/wardrobe.mjs"
import {Conversation} from "../../plugins/StudioVoice/conversation.mjs"
import {compact,request,review} from "../../plugins/StudioVoice/director.mjs"
for(const [text,key] of [
  ["Undress","removeAll"],["Take all your clothes off.","removeAll"],["Strip completely","removeAll"],
  ["Put all my clothes back on","dressAll"],["Get dressed again","dressAll"],
  ["Take my shirt off","removeTop"],["Remove my bra","removeBra"],["Remove the dress","removeDress"],
  ["Take off your stockings","removeSocks"],["Take off your boots","removeShoes"],
  ["Leave my underwear on","underwearOnly"],["Enlève tout","removeAll"],["Rhabille-toi","dressAll"]
])assert.equal(clothingIntent(text)?.key,key,text)
for(const text of ["don't undress","not naked","what if we undress","take off one of my clothes","do not remove my shirt","cancel","get naked except for the shoes"])
  assert.equal(clothingIntent(text),null,text)
assert(ambiguousClothes("remove one of my clothes"))
assert.deepEqual(clothingIntent("Only if I’m naked."),{key:"removeAll",conditional:true})
const actor={name:"Dana",id:"a",age:22,mono:true,guided:true,wardrobeReady:true,
  clothes:["shirt","boots"],actions:["stop","lookLeft","removeAll","removeShoes","underwearOnly"],choices:{removeAll:"Undress completely"},
  yaw:0,pitch:0,position:[0,0],heading:0,pose:"dePieRigida",face:true}
const actions=[],c=new Conversation(()=>actor,{respond:async()=>{throw Error("unexpected model call")}},async (key,shoes,id,amount)=>{
  actions.push([key,amount])
  if(key==="removeAll"){actor.clothes=[];return "Removed shirt, boots"}
  return "Requested."
})
const say=async text=>{c.current=text;c.generation++;c.speech=Date.now()-1900;await c.direct("example")}
await say("Only if I'm naked")
assert.equal(c.shoot.status,"wardrobe")
await say("No")
assert.equal(actions.length,0)
await c.shoot.handle("resume")
await say("Only if I'm naked")
await say("Yes")
assert.deepEqual(actions.map(a=>a[0]),["removeAll","lookLeft"])
actor.amount={min:10,max:1000}
await say("yes");await say("5000000")
assert.equal(actions.length,2)
await say("100 dollars")
assert.deepEqual(actions.at(-1),["gameAmount",100])
actor.amount=null
for(let n=0;n<100;n++){
  actor.actions.push("native_Contact_"+n);actor.choices["native_Contact_"+n]="Request a particular area "+n
}
const original=actor.actions.length
const data=compact(actor,"area 98")
assert.equal(data.actions.length,original)
assert(Buffer.byteLength(JSON.stringify(request(actor,"h".repeat(1200),"area 98")))<16000)
const result={status:"completed",value:JSON.stringify({action:"native_Contact_98",requireShoes:false,hint:"Native request"})}
assert.equal(review(result,actor).action,"native_Contact_98")
actor.actions=actor.actions.filter(k=>k!=="native_Contact_98")
assert.equal(review(result,actor).action,"none")
assert.equal(clothingIntent("Take off your lace choker.")?.key,"removeAccessory")
assert.equal(clothingIntent("Take off your black leather jacket.")?.key,"removeJacket")
assert.equal(clothingIntent("Please first remove your glasses.")?.key,"removeGlasses")
for(const t of ["Not if it's cold. Take off your shirt.","Take off everything except your shoes","Take off your shirt and shoes"])assert.equal(clothingIntent(t),null,t)
console.log("Passed wardrobe commands, cancellation, conditional order, amount checks, large menu and stale actions.")