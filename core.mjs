export function makeState(){return {str:50,dex:35,int:30,hp:50,mana:30,stamina:35,gold:0,skills:{Swordsmanship:0,Tactics:0,Magery:0,Healing:0,Taming:0,Mining:0,Blacksmithing:0},locks:{},bag:{reagent:20,bandage:5,ore:0,ingot:0},weapon:8,ghost:false,corpse:null}}

export function gain(s,k,n=1){if(!Object.hasOwn(s.skills,k)||["hold","down"].includes(s.locks[k]))return false;let v=s.skills[k],a=Math.min(n,1000-v),total=Object.values(s.skills).reduce((x,y)=>x+y,0),need=Math.max(0,total+a-7000),down=Object.keys(s.skills).filter(x=>s.locks[x]==="down"&&x!==k);if(down.reduce((x,y)=>x+s.skills[y],0)<need)return false;for(const x of down){const d=Math.min(s.skills[x],need);s.skills[x]-=d;need-=d;}s.skills[k]+=a;return a>0}

export function die(s,x,y){if(s.ghost)return false;s.corpse={x,y,bag:{...s.bag},gold:s.gold};s.bag={};s.gold=0;s.hp=0;s.ghost=true;return true}

export function revive(s){if(!s.ghost)return false;s.ghost=false;s.hp=Math.ceil(s.str/2);return true}

export function recover(s,x,y){if(s.ghost||!s.corpse||Math.hypot(x-s.corpse.x,y-s.corpse.y)>48)return false;for(const [k,v] of Object.entries(s.corpse.bag))s.bag[k]=(s.bag[k]||0)+v;s.gold+=s.corpse.gold;s.corpse=null;return true}

export function craft(s){if((s.bag.ingot||0)<3)return false;s.bag.ingot-=3;s.weapon=Math.max(s.weapon,12);gain(s,"Blacksmithing");return true}
