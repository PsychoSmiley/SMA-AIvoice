// In guided play the caller owns the model. Only explicit directions target Alex.
export const alexTopic=t=>alexIntent(t)!==null||/\b(?:kiss|caress|touch|come closer|step back|back up|move yourself|walk around|move around|blow ?job|oral(?: sex| interaction)?|partnered sex|have sex|embrasse|caresse|approche|recule)\b/i.test(t)
export function alexIntent(text){
  const t=text.toLowerCase().replace(/’/g,"'").replace(/\bi wanna\b/g,"i want to").replace(/[.!?…,]/g," ").replace(/\s+/g," ").trim()
    .replace(/^(?:(?:alex|hey|please|can you|could you|would you|will you|i want you to|i'd like you to|why don't you|est-ce que tu peux|peux-tu|tu peux) )+/,"")
    .replace(/ (?:for me|please|alex|s'il te plaît)$/,"")
  if(/^(?:move|walk|step|go|come)(?: yourself)? (?:around|to the side|round)(?: me| a little)?$/.test(t))return "alexLeft"
  if(/^(?:move|walk|step|go|come)(?: yourself)? (?:around me |to )?(?:your |the )?(?:right|other side)$/.test(t))return "alexRight"
  if(/^(?:move|walk|step|go|come)(?: yourself)? (?:around me |to )?(?:your |the )?left$/.test(t))return "alexLeft"
  if(/^(?:come here|come over|come to me|come closer|walk (?:over )?to me|move closer|step closer|come (?:a little |one step )?nearer|approche(?:-toi)?|t'approcher|venir (?:ici|plus près)|viens (?:ici|plus près))$/.test(t))return "alexNear"
  if(/^(?:back (?:up|off|away)|(?:step|move|walk) (?:away|back|backwards?)(?: from me)?|give me (?:a little |some )?space|reculer?(?: un peu)?|éloigne-toi|t'éloigner)$/.test(t))return "alexBack"
  if(/^(?:face me|turn (?:towards?|to face) me|look at me|regarde-moi|me regarder|tourne-toi vers moi|te tourner vers moi)$/.test(t))return "alexFace"
  if(/^(?:kiss (?:my (?:face|cheeks?)|me(?: on (?:the|my) cheek)?)|give me a (?:cheek )?kiss|embrasse-moi(?: sur la joue)?)$/.test(t))return "alexKissFace"
  if(/^(?:caress|touch|stroke|caresse) (?:my (?:face|cheeks?)|ma joue|mon visage)$/.test(t))return "alexCaressFace"
  if(/^(?:(?:let me|i want to|can i|i'd like to|i'll) give you (?:a )?(?:blow ?job|bj|oral sex)|let's (?:try|do|have) oral sex)$/.test(t))return "alexOral"
  if(/^(?:(?:uh|um) )?join the requested oral interaction(?: using the game contact controller)?$/.test(t))return "alexOral"
  if(/^(?:i'd like you to )?join the requested partnered sex interaction(?: using the game controller)?$/.test(t))return "alexPartner"
  if(/^(?:let's have sex|i want to have sex with you|have sex with me|let's make love|make love to me)$/.test(t))return "alexPartner"
  return null
}
export function locationIdea(text,actions){
  text=text.toLowerCase().replace(/’/g,"'")
  if(/\b(?:no|not|never|don't|stop|can't|cannot|shouldn't|wouldn't|rather than|instead of|why|explain|where|don't want)\b/.test(text))return null
  const wall=/\bwall\b/i.test(text),desk=/\bdesk\b/i.test(text)
  if(wall===desk)return null
  if(!/\b(go|goes|move|stand|pose|walk|beside|towards?|something|let's|how about)\b/i.test(text))return null
  const key=actions.find(a=>wall?/^mark_.*wall/i.test(a):/^mark_Desk(?!.*wall)/i.test(a))
  return key?{key,text:wall?"walk to the wall":"stand beside the desk"}:null
}
