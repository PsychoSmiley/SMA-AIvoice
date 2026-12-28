// Gemini Duplex can skip its tool and accepts no text during a call. It does watch its
// camera, so confirmed facts go in a strip under the picture that only she receives.
const failed=/unavailable|no longer|reject|not confirmed|no game confirmation|cannot|unable|busy|pending|interrupted|blocked|failed|changed|invalid/i
const travel=/^(?:mark_|comeOver|comeClose|approach|goMirror|step)/
const garments=(s,verb)=>Object.entries(s.choices||{})
  .filter(([key])=>key.startsWith(verb)&&!/Item-?\d|All$/.test(key))
  .flatMap(([,label])=>label.replace(/^\w+ /,"").split(/, (?=[A-Z]\w+(?: \(|,|$))/))
  .map(t=>{
    const [,slot,name]=t.match(/^(\w+)(?: \((.*)\))?$/)||[]
    return slot==="Accessory"?(name||"accessory").toLowerCase():(slot||t).replace(/([a-z])([A-Z])/g,"$1 $2").toLowerCase()
  })
const stance=pose=>/^(?:dePie|standing|None)/.test(pose)?"Standing":/sit|sentada/i.test(pose)?"Sitting":/kneel/i.test(pose)?"Kneeling":
  /doggy/i.test(pose)?"On all fours":/lay|acostad/i.test(pose)?"Lying down":""
export function remember(c,key,label,result,scene){
  c.did={key,label,failed:failed.test(result),at:Date.now(),from:scene.position,last:scene.position,still:Date.now()}
}
// The game takes no other order until a walk ends, up to about nine seconds.
export function walking(c,s){
  const d=c.did
  return !!d&&!d.failed&&travel.test(d.key)&&Date.now()-d.at<12000&&!s.line&&!s.actions.some(k=>/^(?:step|turn|remove|putOn)/.test(k))
}
const words=t=>t.toLowerCase().replace(/’/g,"'").match(/[\p{L}\p{N}']+/gu)||[]
const roles={spa:"You are the spa attendant, he is your client",hospital:"You are the patient, he is the doctor",photoshoot:"You are the model, he is the photographer"}
// In a job the game writes her lines. She sees each one until she has said it.
function scripted(c,s,now){
  const p=c.script
  if(!p||now-p.at>30000||p.say&&!s.line)return ""
  if(!p.say)return now-p.at<9000?"NOW "+p.cue.replace(/\s*\{.*$/s,"").replace(/[.\s]+$/,""):""
  const line=words(p.say),spoken=words(p.heard)
  return line.filter(x=>spoken.includes(x)).length>=line.length*.6||now-p.at>14000?"You said your line. Listen to him":"SAY \""+p.say+"\""
}
export function senses(c,s,now=Date.now()){
  if(roles[s.location]||s.line){
    const line=scripted(c,s,now)
    return [line,roles[s.location]].filter(Boolean).join(". ").slice(0,300)
  }
  // The game withholds wardrobe choices while she walks. Keep the last verified list.
  const on=garments(s,"remove"),off=garments(s,"putOn"),far=s.proximity?.distance,parts=[]
  if(on.length||off.length)c.outfit={on,off,worn:s.clothes?.length}
  const known=c.outfit?.worn===s.clothes?.length?c.outfit:null
  if(known){
    parts.push("Wearing "+(known.on.join(", ")||"nothing"))
    if(known.off.length)parts.push("Taken off: "+known.off.join(", "))
  }
  const place=[stance(s.pose||""),far==null?"":far<1?"right next to him":far<1.8?"close to him":Math.round(far)+" m from him"].filter(Boolean).join(" ")
  if(place)parts.push(place)
  const d=c.did
  if(d&&now-d.at<25000){
    const moved=(a,b)=>a&&b?Math.hypot(a[0]-b[0],a[1]-b[1]):0
    if(moved(d.last,s.position)>.06){d.last=s.position;d.still=now}
    const resting=now-d.still>1500
    // A final turn at the destination is not another walk.
    if(resting&&moved(d.from,s.position)>.2)d.arrived=true
    const goal=d.key.startsWith("mark_")?"at the "+d.label.replace(/^Walk to /,"").replace(/\d+$/,"").toLowerCase():
      d.key.startsWith("come")?"with him":d.key==="goMirror"?"at the mirror":"where you wanted to go"
    parts.push(d.failed?"Did not happen: "+d.label:
      !travel.test(d.key)?"Just done: "+d.label:
      d.arrived?"You have arrived. You are "+goal+" now":!resting?"Moving: "+d.label:now-d.at>4000?"Could not get there: "+d.label:"Starting: "+d.label)
  }
  return parts.join(". ").slice(0,260)
}
