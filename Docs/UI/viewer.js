"use strict";
const $ = s => document.querySelector(s);
const all = s => [...document.querySelectorAll(s)];
const cards = all("article"), groups = all("section"), selections = [];
const dialog = $("#viewer"), stage = $("#stage"), query = $("#query");
const compare = $("#compare");
let current, visible = cards, origin;
const normalize = value => value.normalize("NFKC").toLowerCase().replace(/\s/g, "");
for (const card of cards) {
    card.search = normalize(card.textContent + card.closest("section").querySelector("h2").textContent + card.id);
    card.querySelector("a").addEventListener("click", event => {
        if (event.ctrlKey || event.metaKey || event.shiftKey) return;
        event.preventDefault();
        show([card]);
    });
    const button = card.querySelector(".pick");
    button.addEventListener("click", () => {
        const index = selections.indexOf(card);
        if (index === -1) {
            if (selections.length === 2) selections.shift();
            selections.push(card);
        } else selections.splice(index, 1);
        for (const item of cards) {
            const b = item.querySelector(".pick"), n = selections.indexOf(item);
            b.setAttribute("aria-pressed", n >= 0);
            b.textContent = n < 0 ? "＋ 比較に追加" : "✓ 比較 " + (n+1) + "　解除";
        }
        compare.disabled = selections.length !== 2;
        compare.querySelector("b").textContent = selections.length + " / 2";
        if (selections.length === 2) show(selections);
    });
}
function show(list) {
    stage.replaceChildren();
    stage.classList.remove("actual");
    $("#zoom").textContent = "原寸";
    current = list.length === 1 ? list[0] : null;
    $("#prev").hidden = $("#next").hidden = !current;
    $("#position").textContent = current ? (visible.indexOf(current)+1) + " / " + visible.length : "2枚比較";
    for (const card of list) {
        const fig = document.createElement("figure"), pane = document.createElement("div");
        const img = card.querySelector("img").cloneNode();
        img.loading = "eager";
        img.removeAttribute("height");
        pane.className = "pane";
        pane.append(img);
        const cap = document.createElement("figcaption"), link = document.createElement("a");
        link.textContent = "PNG ↗";
        link.href = img.src;
        link.target = "_blank";
        link.rel = "noopener";
        cap.append(link, ...[...card.querySelector(".meta").children].map(el => el.cloneNode(true)));
        fig.append(pane, cap);
        stage.append(fig);
    }
    if (!dialog.open) {
        origin = document.activeElement;
        dialog.showModal();
        $("#close").focus();
    }
    dialog.scrollTop = 0;
}
function step(delta) {
    if (current && visible.length) show([visible[(visible.indexOf(current)+delta+visible.length)%visible.length]]);
}
$("#prev").onclick = () => step(-1);
$("#next").onclick = () => step(1);
$("#close").onclick = () => dialog.close();
dialog.addEventListener("close", () => origin?.focus({preventScroll:true}));
$("#zoom").onclick = () => {
    const zoomed = stage.classList.toggle("actual");
    $("#zoom").textContent = zoomed ? "画面に収める" : "原寸";
};
compare.onclick = () => show(selections);
for (const preset of all("[data-pair]")) preset.onclick = () => show(preset.dataset.pair.split(",").map(id => document.getElementById(id)));
function filter() {
    const words = query.value.trim().split(/\s+/).map(normalize);
    for (const card of cards) card.hidden = !words.every(word => card.search.includes(word));
    for (const section of groups) {
        const count = section.querySelectorAll("article:not([hidden])").length;
        const link = $("nav a[href='#"+section.id+"']");
        link.hidden = section.hidden = count === 0;
        link.querySelector("small").textContent = count;
        section.querySelector("small").textContent = count + " 枚";
    }
    visible = cards.filter(c => !c.hidden);
    $("#status").textContent = visible.length + " 枚";
    $("#empty").hidden = visible.length !== 0;
    window.scrollTo(0,0);
}
query.oninput = filter;
document.addEventListener("keydown", event => {
    if (event.isComposing || event.metaKey || event.altKey || event.ctrlKey) return;
    if (dialog.open) {
        if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
            event.preventDefault();
            step(event.key === "ArrowLeft" ? -1 : 1);
        }
    } else if (event.key === "/" && event.target !== query) {
        event.preventDefault(); query.focus(); query.select();
    } else if (event.key === "Escape" && event.target === query) {
        query.value = ""; filter(); query.blur();
    }
});
function highlight() {
    const active = groups.filter(g => !g.hidden && g.getBoundingClientRect().top <= $("header").offsetHeight + 50).pop() || groups.find(g => !g.hidden);
    for (const link of all("nav a")) link.classList.toggle("current", link.hash === "#" + active?.id);
}
document.addEventListener("scroll", highlight, {passive:true});
query.addEventListener("input", highlight);
highlight();
