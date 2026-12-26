// 136列 × 44行の設計見本。列と字幅はゲームと同じ単位で扱う。
const palette = {paper:"#d7e4df",gold:"#f1bf72",sun:"#ffde91",aqua:"#6ce6d2",dim:"#85a0af",
    sky:"#75c5f4",violet:"#cda1fb",line:"#507080",white:"#fff9df",coral:"#ff816d",moss:"#9ed280",local:"#ffeb68"};
const width = value => [...value].reduce((n,ch) => n + (ch.charCodeAt(0)<256 || /[─-▟]/.test(ch) ? 1 : 2),0);
function cut(t,w) {
    if(width(t)<=w) return t;
    let s="";
    for(const ch of t) { if(width(s+ch)>w-2) break; s+=ch; }
    return s+"…";
}
const cycle = (n,size) => (n%size + size)%size;
const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
function paginate(groups,size) {
    return groups.flatMap(g=>{
        const count=Math.max(1,Math.ceil(g.rows.length/size));
        return Array.from({length:count},(_,i)=>({
            name:g.name, part:i+1, parts:count, at:i*size, total:g.rows.length,
            rows:g.rows.slice(i*size,(i+1)*size)
        }));
    });
}
function model(id) {
    const demo=samples[id], state={id,demo,page:0,index:0,detail:0,notice:"",query:"",editing:false,
        favorites:new Set(),memory:new Map(),compare:false,sorting:false,order:5,reverse:false};
    state.letters=alphabet.replace(demo.reserve||"","");
    state.groups=demo.groups.map(g=>({...g}));
    state.pages=paginate(state.groups,state.letters.length);
    state.page=demo.startGroup||0;
    state.index=demo.start||0;
    state.detail=demo.detail||0;
    return state;
}
function refreshActions(s) {
    const all=s.groups[1].rows;
    s.groups.at(-1).rows=all.filter(e=>s.favorites.has(e));
    const matches=all.filter(e=>(e.name+e.pages[0].lines.join("")).includes(s.query));
    s.pages=paginate(s.query?[group("検索「"+s.query+"」",matches)]:s.groups,s.letters.length);
    s.page=Math.min(s.page,s.pages.length-1);
    s.index=Math.min(s.index, Math.max(0,s.pages[s.page].rows.length-1));
}
function searchActions(s,value) {
    s.editing=false;
    s.query=value.trim();
    s.page=s.query?0:1;
    s.index=s.detail=0;
    s.memory.clear();
    refreshActions(s);
}
const sortNames=["名前","重量","価格","レアリティ","入手順","標準"];
const sortHints=["表示名で並べる。","同じ品をまとめた重さで比べる。","同じ品をまとめた価格で比べる。",
    "未鑑定の品は順序に関係なく最後に並ぶ。","手に入れた順で並べる。","元の並びに戻す。"];
const sortable=s=>s.id==="inventory"||s.id==="potion";
const comparable=row=>row&&/^[)\]] /.test(row.name);
function setSort(s,i) {
    s.option=i;
    s.down=i===s.order?s.reverse:[1,2,3].includes(i);
}
function focusItem(s,item) {
    s.page=s.pages.findIndex(p=>p.rows.includes(item));
    s.index=s.pages[s.page].rows.indexOf(item);
}
function sortKey(s,k,row) {
    if(!s.sorting) {s.sorting=true;setSort(s,s.order===5?0:s.order);return;}
    if(k==="Escape"||k==="Shift+S"){s.sorting=false;return;}
    if(k==="ArrowLeft"||k==="ArrowRight"){if(s.option!==5)s.down=!s.down;return;}
    const letter=alphabet.slice(0,6).indexOf(k.toUpperCase());
    if(letter<0 && k!=="Enter" && k!==" ") {
        const next=k==="Home"?0:k==="End"?5:Math.max(0,Math.min(5,s.option+(k==="ArrowDown"?1:k==="ArrowUp"?-1:0)));
        if(next!==s.option)setSort(s,next);
        return;
    }
    if(letter>=0 && letter!==s.option)setSort(s,letter);
    s.order=s.option;s.reverse=s.down;s.sorting=false;
    const ranks=["コモン","アンコモン","レア","エピック","レジェンダリー","ユニーク"];
    const name=r=>r.name.slice(2).split(" ×")[0];
    const value=r=>[null,r.grams,r.price,ranks.indexOf(r.rarity),r.acquired][s.order];
    const collator=new Intl.Collator("ja");
    const groups=s.groups.map(g=>({...g,rows:s.order===5?g.rows:[...g.rows].sort((a,b)=>{
        if(s.order===3&&!!a.rarity!==!!b.rarity)return a.rarity?-1:1;
        if(s.order===2&&(a.price==null||b.price==null))return Number(a.price==null)-Number(b.price==null);
        const diff=s.order===0?collator.compare(name(a),name(b)):value(a)-value(b);
        return diff*(s.reverse?-1:1);
    })}));
    s.pages=paginate(groups,s.letters.length);
    s.memory.clear();focusItem(s,row);
}
function drawSort(put,s) {
    put(69,0,"並べ替え","gold");
    put(69,1,"選択中の品を保って一覧の順番を変える。","dim");
    sortNames.forEach((label,i)=>{
        const on=i===s.option;
        if(on)put(69,i+3,">","aqua");
        put(71,i+3,alphabet[i]+")",on?"aqua":"dim");
        put(74,i+3,label,on?"aqua":"paper");
        if(on&&i!==5)put(99,i+3,s.down?"↓ 降順":"↑ 昇順","aqua");
        if(i===s.order)put(123,i+3,"選択中","moss");
    });
    put(69,10,sortHints[s.option],"dim");
    put(2,43,"[↑↓]選択  [←→]昇順・降順  [A-F/Enter]決定  [Esc]取消","aqua");
}
const signed=n=>n>0?"+"+n:String(n);
const deltaTint=n=>n>0?"moss":n<0?"coral":"paper";
function drawCompare(put,item,expand) {
    const armor=item.name.startsWith("]"), old=ordinary[armor?1:0], takingOff=item.worn;
    const slot=armor?"胴":takingOff?"両手":"右手";
    const problem=takingOff?"持ち物がいっぱいだ。":!item.rarity?"未鑑定のため比較できない。":"";
    if(expand){
        put(69,0,"装備比較  /  "+slot,"aqua");
        put(69,1,"解説 1/1","dim");
        put(69,2,"現在  "+old.name.slice(2),"dim");
        put(69,3,"変更  "+(takingOff?"装備なし":item.name.slice(2)),"white");
    }else{
        put(69,26,"─".repeat(65),"line");
        const title=takingOff?"外した後の情報":"装備後の情報";
        put(69+Math.floor((65-width(title))/2),27,title,"aqua");
        put(117,27,slot,"dim");
    }
    if(problem){put(69,expand?4:29,problem,"gold");return;}
    const next=item.info;
    const combat=[["攻撃力",12,next.attack-old.info.attack],["防御力",8,next.defense||0]];
    const mods=[...Object.entries(next.stats||{}).map(([k,v])=>[k,12,v]),
        ...Object.entries(next.skills||{}).map(([k,v])=>[k+"技能",3,v]),["魔力",11,-1]];
    const whole=next.whole||{},local=next.local||{},elements=[...new Set([...Object.keys(whole),...Object.keys(local)])];
    const powers=[...(item.abilities||[]).map(([n,d])=>[n,d,1]),...old.abilities.map(([n,d])=>[n,d,-1])];
    if(expand){
        put(101,1,"現在","dim");put(113,1,"変更後","dim");put(125,1,"増減","dim");
        let y=4;
        const block=(title,rows,part=false)=>{
            if(!rows.length)return;
            put(69,y++,title,"gold");
            for(const [label,before,diff] of rows){
                put(69,y,label,part?"local":"paper");put(101,y,String(before),"dim");
                put(113,y,String(before+diff),"white");put(125,y++,signed(diff),part?"local":deltaTint(diff));
            }
        };
        block("戦闘力",combat);block("能力・技能",mods);
        block("全身耐性",Object.entries(whole).map(([k,v])=>[k,2,v]));
        block("部位耐性",Object.entries(local).map(([k,v])=>[k+"  右手",0,v]),true);
        put(69,y++,"特殊能力","gold");
        for(const [n,d,v] of powers)put(69,y++,(v>0?"[+]  ":"[-]  ")+n+"  "+d,deltaTint(v));
        return;
    }
    put(69,29,"戦闘力","dim");put(90,29,"耐性","dim");put(100,29,"全身","dim");
    put(106,29,"部位","local");put(114,29,"特殊能力","dim");
    combat.forEach(([name,base,diff],j)=>{
        put(69,30+j,name);put(78,30+j,String(base+diff)+(diff?" "+signed(diff):""),deltaTint(diff));
    });
    put(69,33,"能力・技能","dim");
    mods.forEach(([n,_,v],j)=>put(69,34+j,n+" "+signed(v),deltaTint(v)));
    elements.forEach((name,j)=>{
        put(90,30+j,name);
        if(whole[name])put(100,30+j,signed(whole[name]),deltaTint(whole[name]));
        if(local[name])put(106,30+j,signed(local[name]),"local");
    });
    powers.forEach(([n,_,v],j)=>put(114,30+j,(v>0?"+ ":"- ")+n,deltaTint(v)));
}
function key(s,k) {
    const left=s.pages[s.page], n=left.rows.length, row=left.rows[s.index];
    if(s.editing) return;
    if(k==="Escape" && s.notice){s.notice="";return;}
    s.notice="";
    if(s.sorting||k==="Shift+S"&&sortable(s)){sortKey(s,k,row);return;}
    if(k==="Escape"&&s.compare){s.compare=false;return;}
    if(s.id==="inventory" && k.toUpperCase()==="X"){s.compare=comparable(row)&&!s.compare;return;}
    if(k==="Escape"){
        if(s.query) searchActions(s,"");
        else return "exit";
    } else if(["Tab","BackTab","PageUp","PageDown"].includes(k)) {
        s.compare=false;
        if(s.pages.length===1) return;
        s.memory.set(s.page,s.index);
        const step=(k==="Tab"||k==="PageDown")?1:-1;
        if(k.startsWith("Page") && !s.query && s.groups.length>1) {
            const next=cycle(s.groups.findIndex(g=>g.name===left.name)+step,s.groups.length);
            s.page=s.pages.findIndex(page=>page.name===s.groups[next].name);
        } else s.page=cycle(s.page+step,s.pages.length);
        s.index=Math.min(s.memory.get(s.page)||0,Math.max(0,s.pages[s.page].rows.length-1));
        s.detail=0;
    } else if(s.id==="actions" && k==="/") {
        s.editing=true;
    } else if(s.id==="actions" && k.toUpperCase()==="F" && row) {
        if(s.favorites.has(row)) s.favorites.delete(row); else s.favorites.add(row);
        refreshActions(s);
    } else if(!row) return;
    else if(k==="ArrowLeft"||k==="ArrowRight"){
        if(!s.compare)s.detail=cycle(s.detail+(k==="ArrowRight"?1:-1),row.pages.length);
    } else if(["ArrowUp","ArrowDown","Home","End"].includes(k)){
        const i=k==="Home"?0:k==="End"?n-1:Math.max(0,Math.min(n-1,s.index+(k==="ArrowDown"?1:-1)));
        if(i!==s.index){s.index=i;s.detail=0;}
        if(!comparable(left.rows[i]))s.compare=false;
    } else {
        const i=k==="Enter"?s.index:s.letters.indexOf(k.toUpperCase());
        if(i<0 || i>=n) return;
        if(i!==s.index){s.index=i;s.detail=0;}
        const target=left.rows[i];
        s.compare=false;
        s.notice=target.disabled?"ストックがない。":"見本で選択した項目  "+target.name;
    }
}
function frame(s) {
    const marks=[], left=s.pages[s.page], n=left.rows.length, selected=left.rows[s.index];
    function put(x,y,text,color="paper") {
        if(!text) return;
        marks.push({x,y,text,color:palette[color]});
    }
    for(let y=0;y<43;y++) put(67,y,"│","line");
    put(2,0,s.demo.title+"  "+s.demo.meta,"gold");
    const head="一覧 "+(s.page+1)+"/"+s.pages.length+"  ";
    const tail="  "+(n?left.at+s.index+1:0)+"/"+left.total+"件";
    const order=s.order===5?"":sortNames[s.order]+(s.reverse?" ↓  ":" ↑  ");
    put(2,1,head+cut(order+left.name,64-width(head+tail))+tail,"dim");
    const inv=s.id==="inventory", action=s.id==="actions";
    if(!n)put(2,2,s.query?"該当する行動がない。":"登録はまだない。","dim");
    left.rows.forEach((item,i)=>{
        const y=i+2, on=s.index===i;
        if(on) put(2,y,">","aqua");
        put(3,y,s.letters[i]+")",on?"aqua":"dim");
        if(inv && item.worn)put(6,y,"E","moss");
        if(action && s.favorites.has(item))put(6,y,"*","gold");
        const x=inv||action?8:6;
        put(x,y,cut(item.name,66-x),item.color||(on?"aqua":"paper"));
    });
    if(s.sorting){drawSort(put,s);return marks;}
    const gear=inv&&comparable(selected);
    if(s.compare&&gear)drawCompare(put,selected,true);
    else if(selected) {
        const detail=selected.pages[s.detail];
        put(69,0,cut(selected.name,65),selected.color||"white");
        put(69,1,"解説 "+(s.detail+1)+"/"+selected.pages.length+"  "+detail.title,"aqua");
        detail.lines.forEach((t,i)=>{
            const tint=(t.startsWith("【") || t.startsWith("= "))?"gold":selected.disabled?"dim":/ [-][0-9]+$/.test(t)?"coral":
                / [+][0-9]+$/.test(t)?"moss":"paper";
            put(69,i+2,t,tint);
        });
        if(gear)drawCompare(put,selected,false);
    } else put(69,0,"選択なし","dim");
    if(s.notice)put(69,2+selected.pages[s.detail].lines.length,cut(s.notice,65),"sun");
    const guides=[];
    if(s.editing)guides.push("[Enter]検索","[Esc]取消");
    else {
        if(n>1)guides.push("[↑↓]選択");
        if(!s.compare&&selected?.pages.length>1)guides.push("[←→]解説");
        if(s.pages.length>1)guides.push("[Tab]次頁","[Shift+Tab]前頁");
        if(n) {
            const used=s.letters.slice(0,n);
            const range=inv&&n>23?"A-W/Y"+(n>24?"-Z":""):used.includes("G")&&action?"A-E/G"+(n>6?"-"+used.at(-1):""):"A"+(n>1?"-"+used.at(-1):"");
            guides.push("["+range+"]選択");
            if(!selected.disabled)guides.push("[Enter]決定");
        }
        if(action) {
            if(n)guides.push(s.favorites.has(selected)?"[F]解除":"[F]登録");
            guides.push("[/]検索");
        }
        if(gear)guides.push(s.compare?"[X]解説":"[X]比較");
        if(sortable(s))guides.push("[Shift+S]並べ替え");
        guides.push(s.notice?"[Esc]閉じる":s.compare?"[Esc]閉じる":s.query?"[Esc]検索解除":"[Esc]戻る");
    }
    put(2,43,guides.join("  "),"aqua");
    return marks;
}
