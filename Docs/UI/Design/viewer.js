"use strict";
const $ = s => document.querySelector(s);
const screenView=$("#screen"), ctx=screenView.getContext("2d"), input=$("#search");
let state, oldView=false;
function redraw() {
    const marks=frame(state);
    for(const b of $("#shortcuts").children)
        b.setAttribute("aria-pressed",String(state.pages[state.page].rows[state.index]===state.demo.examples[b.textContent]));
    $("#compare").hidden=state.id!=="inventory";
    $("#compare").disabled=state.sorting||!comparable(state.pages[state.page].rows[state.index]);
    $("#compare").textContent=state.compare?"X 解説":"X 比較";
    $("#sort").hidden=!sortable(state);
    $("#sort").setAttribute("aria-pressed",String(state.sorting));
    $("#pad [data-input=ArrowLeft]").textContent=state.sorting?"← 順序":"← 解説";
    $("#pad [data-input=ArrowRight]").textContent=state.sorting?"順序 →":"解説 →";
    ctx.fillStyle="#090f19";ctx.fillRect(0,0,1360,880);
    ctx.textAlign="center";ctx.textBaseline="middle";
    for(const mark of marks) {
        let x=mark.x;
        for(const ch of mark.text){
            const cells=width(ch);
            ctx.font=ch==="│"?'20px "Consolas",monospace':cells===1?'bold 17.6px "Consolas",monospace':'18.3px "BIZ UDゴシック","MS Gothic",monospace';
            ctx.fillStyle=mark.color;
            ctx.fillText(ch,(x+cells/2)*10,mark.y*20+10.5,cells*10);
            x+=cells;
        }
    }
    $("#live").textContent=marks.filter(m=>m.x>=69 || m.y===1 || m.y===43).map(m=>m.text).join("。");
    if(state.editing) {
        input.hidden=false;input.value=state.query;input.focus();input.select();
    } else input.hidden=true;
}
function showBefore(value) {
    oldView=value;
    $("#before").hidden=!value;
    screenView.hidden=value;
    $("#pad").hidden=value;
    $("#shortcuts").hidden=value;
    if(value){input.hidden=true;state.editing=false;}
    $("#old").setAttribute("aria-pressed",String(value));
    $("#new").setAttribute("aria-pressed",String(!value));
    $("#caption").textContent=value?"変更前の図録を表示中。所持品や人物の条件は操作見本と異なります。":state.demo.caption;
    if(!value)redraw();
}
function select(id,focus=false) {
    state=model(id);
    for(const b of $("#demos").children)b.setAttribute("aria-pressed",String(id===b.dataset.id));
    const shortcuts=$("#shortcuts");
    shortcuts.replaceChildren();
    for(const [label,example] of Object.entries(state.demo.examples||{})){
        const b=document.createElement("button");
        b.type="button";b.textContent=label;
        b.onclick=()=>{
            focusItem(state,example);state.detail=0;state.notice="";state.sorting=state.compare=false;
            redraw();screenView.focus({preventScroll:true});
        };
        shortcuts.append(b);
    }
    $("#before").src="../shots/"+state.demo.before+".png";
    $("#before").alt="変更前の画面 "+state.demo.label;
    showBefore(false);
    if(focus)screenView.focus({preventScroll:true});
}
for(const [id,demo] of Object.entries(samples)) {
    const b=document.createElement("button");
    b.type="button";b.textContent=demo.label;b.dataset.id=id;
    b.onclick=()=>select(id,true);
    $("#demos").append(b);
}
function send(k) {
    if(state.editing) {
        if(k==="Enter")searchActions(state,input.value);
        else if(k==="Escape")state.editing=false;
        else return;
    } else if(key(state,k)==="exit") {
        $("#reset").focus({preventScroll:true});return;
    }
    if(!state.editing)screenView.focus({preventScroll:true});
    redraw();
}
screenView.addEventListener("keydown",e=>{
    if(e.ctrlKey||e.metaKey||e.altKey||e.isComposing)return;
    let k=e.key==="Tab"&&e.shiftKey?"BackTab":e.key;
    if(e.shiftKey&&e.key.toLowerCase()==="s"&&sortable(state))k="Shift+S";
    if(/^Numpad[2468]$/.test(e.code)) k={Numpad2:"ArrowDown",Numpad4:"ArrowLeft",Numpad6:"ArrowRight",Numpad8:"ArrowUp"}[e.code];
    if(!/^[a-zA-Z/]$/.test(k)&&!["Shift+S","ArrowUp","ArrowDown","ArrowLeft","ArrowRight","Tab","BackTab","PageDown","PageUp","Enter","Escape","Home","End"].includes(k))return;
    e.preventDefault();send(k);
});
screenView.addEventListener("pointerdown",()=>screenView.focus({preventScroll:true}));
input.addEventListener("keydown",e=>{
    if(e.isComposing) return;
    if(e.key==="Enter"||e.key==="Escape"){e.preventDefault();send(e.key);}
    if(e.key==="Tab")e.preventDefault();
});
$("#old").onclick=()=>showBefore(true);
$("#new").onclick=()=>{showBefore(false);screenView.focus({preventScroll:true});};
$("#reset").onclick=()=>select(state.id,true);
for(const b of document.querySelectorAll("[data-input]"))b.onclick=()=>send(b.dataset.input);
select(Object.hasOwn(samples,location.hash.slice(1))?location.hash.slice(1):"inventory");
