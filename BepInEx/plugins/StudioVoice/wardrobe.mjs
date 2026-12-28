import {lastSentence} from "./stage.mjs"
// Fast path for explicit, single wardrobe directions. Let the director handle
// combined motions, exceptions and ambiguous references against current choices.
const tidy=t=>t.trim().toLowerCase().replace(/’/g,"'").replace(/[.!?,…]+/g," ").replace(/\s+/g," ").trim()
const slots=[
  ["Shoes",/^(?:shoes?|boots?|heels?|sneakers?|sandals?|chaussures?|talons?)$/],
  ["Socks",/^(?:stockings?|socks?|tights|nylons?|pantyhose|bas|chaussettes?)$/],
  ["Jacket",/^(?:jacket|blazer|coat|cardigan|veste)$/],
  ["Top",/^(?:shirt|t[ -]?shirt|top|blouse|sweater|chemise|haut)$/],
  ["Dress",/^(?:dress|robe)$/],
  ["Bottom",/^(?:bottoms?|skirt|shorts|trousers|jeans|pants|jupe|pantalon)$/],
  ["Bra",/^(?:bra|brassiere|soutien[ -]gorge)$/],
  ["Underwear",/^(?:underwear|panties|briefs|thong|knickers|culotte|string)$/],
  ["Swimsuit",/^(?:swimsuit|bikini|one piece|maillot)$/],
  ["Glasses",/^(?:glasses|sunglasses|spectacles|lunettes)$/],
  ["Gloves",/^(?:gloves?|gants?)$/],["Hat",/^(?:hat|cap|chapeau)$/],
  ["Accessory",/^(?:choker|necklace|bracelet|accessory|collier)$/]
]
const describing=/^(?:(?:little|cute|pretty|tight|short|long|high|dark|light|black|white|red|pink|blue|green|grey|gray|brown|purple|yellow|lace|lacy|leather|satin|silk|cotton|denim|latex|velvet|mini|micro|pleated) )+/
const naked=/^(?:i'm |i am |i can be |i get |i go |we go |you get |you are |you go |you strip |i strip )?(?:fully |completely )?(?:naked|nude|undressed|stripped|nue?)$/
const full=/^(?:undress(?: me| yourself)?|strip(?: down| off)?|get (?:undressed|naked|nude)|go (?:naked|nude)|remove (?:it all|everything)|take (?:it all|everything|all (?:of )?(?:my|your) clothes) off|take off (?:everything|all (?:of )?(?:my|your) clothes)|(?:take off|remove) (?:my|your|all) clothes|déshabille(?:-toi|-moi)?|enlève tout)$/
const restore=/^(?:get dressed(?: again)?|dress(?: me| yourself)?(?: again)?|redress|put (?:everything|it all|(?:all )?(?:my|your|the) clothes|(?:my|your|the) outfit) (?:back )?on|restore (?:the |my |your )?(?:outfit|clothes)|rhabille-toi)$/
export const wardrobeTopic=t=>/\b(?:undress|naked|nude|dress|dressed|redress|strip|clothes|outfit|underwear|panties|bra|stockings|socks|skirt|trousers|pants|jacket|glasses|top|shirt|bottoms|choker|robe|culotte|déshabille|rhabille)\b/i.test(t)
export function clothingIntent(text){
  const last=lastSentence(text)
  return pieceIntent(text)??(last?pieceIntent(last):null)
}
function pieceIntent(text){
  let t=tidy(text)
  if(/^(?:only if|on condition that|seulement si) /.test(t)){
    const condition=t.replace(/^(?:only if|on condition that|seulement si) /,"")
    if(naked.test(condition)||full.test(condition))return {key:"removeAll",conditional:true}
    if(/^(?:i'm |i am |you're |you are )?(?:only )?in (?:my |your )?(?:underwear|lingerie)$/.test(condition))return {key:"underwearOnly",conditional:true}
    return null
  }
  t=t.replace(/^(?:ok(?:ay)? |yes |sure |um |now |first |just |also |please |can you |could you |would you |let me |i want to |i want you to |i'll |let's )+/,"").replace(/ please$/,"")
  if(restore.test(t)||/^(?:put clothes (?:back )?on|restore everything|put (?:on|back on) (?:all )?(?:my|your|the) clothes)$/.test(t))return {key:"dressAll"}
  if(/^(?:strip down to|undress down to|keep (?:only )?|leave (?:only )?|remove everything except|take everything off except|down to) *(?:my |your |the )?(?:underwear|bra and panties|lingerie)(?: on)?$/.test(t))return {key:"underwearOnly"}
  if(full.test(t)||/^(?:take (?:my|your|the) clothes off|remove all (?:of )?(?:(?:my|your|the) )?(?:clothes|clothing)|(?:strip|undress) (?:fully|completely)|get (?:fully|completely) (?:naked|undressed)|take it all off)$/.test(t))return {key:"removeAll"}
  const off=t.match(/^(?:take off|remove|slip off|lose|enlève|retire) (.+)$/)||t.match(/^(?:take|slip) (.+) off$/)
  const on=t.match(/^(?:put (?:back )?on|restore|wear|remets) (.+)$/)||t.match(/^put (.+?) (?:back )?on$/)
  if(!off&&!on)return null
  const piece=(off||on)[1].replace(/^(?:(?:my|your|the|these|those|mes|tes|les|le|la|ma|ta|mon|ton) )+/,"").replace(describing,"")
  const slot=slots.find(([,p])=>p.test(piece))?.[0]
  return slot?{key:(off?"remove":"putOn")+slot}:null
}
export function readyFor(s,key){
  if(!s.wardrobeReady)return false
  if(key==="removeAll")return s.clothes?.length===0
  if(key==="dressAll")return !s.actions.includes("dressAll")&&s.clothes?.length>0
  return false
}
export function ambiguousClothes(text){
  return /\b(?:one of my clothes|one (?:garment|item|piece of clothing)|something off|some clothes|an item of clothing)\b/i.test(text)&&!/\b(?:shoes?|boots?|heels?|shirt|jacket|top|bra|skirt|socks|pants|dress)\b/i.test(text)
}