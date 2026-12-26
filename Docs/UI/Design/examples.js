// 一覧の表示と遷移を試すための固定例。ゲームのデータやセーブには接続しない。
const section = (title, ...lines) => ({title, lines});
const overview = (...lines) => section("概要", ...lines);
const facts = (...lines) => section("効能", ...lines);
const record = (...lines) => section("来歴", ...lines);
const entry = (name, ...pages) => ({name, pages});
const simple = (name, text, props = {}) => ({...entry(name, overview(text)), ...props});
const group = (name, rows) => ({name, rows});
// 見本の材質。耐久性と着用者の耐性は別に扱う。
const materials = {
    "銅":{corrodes:true, conductive:true}, "玄武岩":{brittle:true}, "鮫肌":{corrodes:true},
    "鉄":{corrodes:true, conductive:true}, "鋼":{corrodes:true, conductive:true}, "金":{conductive:true},
    "牛革":{burns:true, corrodes:true}, "清水":{waterWeak:true, conductive:true}, "紙":{burns:true, waterWeak:true},
    "木綿":{burns:true}, "麻布":{burns:true}, "穀物":{burns:true}, "生もの":{}, "樫":{burns:true},
    "杉":{burns:true}, "蝋":{burns:true}
};
function properties(material, waterSensitive, unique) {
    const m=materials[material], immune=[];
    if(unique||!m.burns)immune.push("火炎");
    if(unique||!(waterSensitive && m.waterWeak))immune.push("冷気");
    const lines=["それは"+material+"で出来ている。"];
    if(immune.length)lines.push("それは"+immune.join("と")+"で破壊されない。");
    if(!unique&&m.brittle)lines.push("それは割れる。");
    if(!unique&&m.corrodes)lines.push("それは腐食する。");
    if(m.conductive)lines.push("それは電気を通す。");
    return lines;
}
function bonuses(values={},suffix="") {
    return Object.entries(values).filter(([,n])=>n!==0).map(([name,n])=>
        name+(name.endsWith(suffix)?"":suffix)+" "+(n>0?"+":"")+n);
}
const kg=grams=>Number((grams/1000).toFixed(3))+" kg";
function item(name, type, material, price, grams, effects, info={}) {
    const {worn=false, rarity="コモン", level=1, count=1, color="", intro=[], history=[]}=info;
    const lines=[rarity+"  Lv "+level,price+" G  重量 "+kg(grams)+(count>1?"（1個）":"")];
    if(info.durability<100)lines.push("耐久 "+info.durability+"/100");
    if(info.attack!==undefined)lines.push("攻撃力 "+info.attack);
    if(info.defense!==undefined)lines.push("防御力 "+info.defense);
    lines.push(...bonuses(info.stats),...bonuses(info.skills,"技能"),...bonuses(info.whole,"耐性"),
        ...intro,"【基本情報】","それは"+type+"だ。",...properties(material,info.waterSensitive,rarity==="ユニーク"),...(info.after||[]));
    const pages=[overview(...lines)];
    const local=bonuses(info.local,"耐性");
    if(effects.length||local.length)pages.push(facts(...effects,...(local.length?["【装備中・局所耐性】",...local]:[])));
    if(history.length)pages.push(record(...history));
    return {...entry(name,...pages),worn,color,grams:grams*count,price:price*count,rarity,info};
}
function unexamined(name,type,grams) {
    return {...entry(name,overview("重量 "+kg(grams),"【基本情報】","それは"+type+"だ。","まだ完全には判明していない。")),color:"dim",grams};
}
const sword=item(") オーク狩りの対炎のカッパーソード +2","片手に装備する剣","銅",14,1595,
    ["【攻撃時】","斬撃  強度15","オークへの攻撃力 +15。"], {
        rarity:"エピック",level:16,color:"violet",durability:83,attack:15,defense:2,
        stats:{筋力:2,知性:2},skills:{窃盗:2},whole:{火炎:2,冷気:-2},local:{電撃:3},
        history:["【製作】","488年  ネメルタ村","【製法】","銅を鍛え、片手で扱える剣に仕上げる。","【歴史】","北の街道を守る衛兵のために打たれた。"]
    });

// 固定処方と歴史で生まれた処方のどちらも、使用できる経路だけを並べる。
function vial(name, price, dose, routes, info={}) {
    const effects=routes.flatMap(([timing,...lines])=>["【"+timing+"】",...lines]);
    return item("! "+name,"ポーション","清水",price,info.grams??250,effects,{
        waterSensitive:true, ...info, after:["【薬の性質】",dose,...(info.notes||[])]
    });
}
const potion=vial("眠りの毒のポーション",32,"液溜まり型  半径1  持続6ターン",[
    ["飲んだ時","薬液 → 接触 → 毒  強度8  100%","自分に毒がたまる。"],
    ["投げた時・薬液に入った時","薬液 → 接触 → 毒  強度8  100%","範囲にいる生物に毒がたまる。"],
    ["薬液に連続2ターンとどまった時","薬液 → 滞在 → 眠気  強度5  60%","眠気で速度が下がる。出るまで再判定しない。"],
    ["薬を塗った武器と矢の命中時","薬液 → 接触 → 毒  強度8  100%","命中した相手に毒がたまる。"]
],{rarity:"レア",level:12,color:"sky",notes:["飲用・投擲・武器と矢への塗布。","自分や仲間も薬液の影響を受ける。"],
    history:["【製法】","毒を持つキノコと湧水を調合する。","【歴史】","街道沿いの狩人が獲物を追うために用いた。"]});
const firstAid=vial("治癒のポーション ×2",7,"飲用・武器と矢への塗布。",[
    ["飲んだ時","治癒  強度6","全体HPを12回復する。","さらに一つ選んで回復する。","全身なら各部位6、指定した部位なら12、","一つの傷なら18。"],
    ["薬を塗った武器と矢の命中時","神聖  強度4","命中した相手に神聖属性の追加攻撃を与える。"]
],{count:2});
const mana=vial("魔力回復のポーション",7,"飲用・武器と矢への塗布。",[
    ["飲んだ時","魔力回復  強度6","自分のMPを6回復する。"],
    ["薬を塗った武器と矢の命中時","魔力吸収  強度3","命中した相手から魔力を吸い取る。"]
]);
const antidote=vial("解毒のポーション",7,"飲用・武器と矢への塗布。",[
    ["飲んだ時","解毒  強度6","体内の毒を最大6減らす。残った毒は消えない。","治癒  強度3","全体HPを6回復し、傷を癒す。"],
    ["薬を塗った武器と矢の命中時","冷気  強度3","命中した相手に冷気の追加攻撃を与える。"]
]);
const fireOil=vial("火油のポーション",12,"武器と矢への塗布専用。",[
    ["使用時","近接武器1本か矢1束に火油を塗る。1瓶消費する。"],
    ["薬を塗った武器と矢の命中時","火炎  強度10","命中した相手に火炎の追加攻撃を与える。"]
],{grams:120});
const unidentified=unexamined("! 未鑑定のポーション","ポーション",250);
const use=(...lines)=>["【使用時】",...lines];
function food(name,material,price,grams,hunger,nutrition,count=1,risk="") {
    const effects=["【食べたとき】","空腹度回復 "+hunger,"= 栄養価 =",
        ...Object.entries(nutrition).map(([stat,value])=>stat+" "+value)];
    if(risk)effects.push(risk);
    return item("% "+name,"食料",material,price,grams,effects,
        {count,intro:["空腹度回復 "+hunger,...(material==="生もの"?["それは新鮮だ。"]:[])]});
}
const ordinary=[
    item(") 魔力の身かわしのバサルトウォーハンマー","両手に装備する戦鎚","玄武岩",18,3720,
        ["【攻撃時】","打撃  強度4","打撲を与える。","【装備中】","身かわしで攻撃を避けやすくなる。"],{worn:true,attack:4,stats:{魔力:1}}),
    item("] 対雷の筋力のシャークスキンコート","胴に装備する外套","鮫肌",12,780,
        [],{worn:true,defense:3,stats:{筋力:1},local:{電撃:2}}),
    item("$ 金貨 134 G","取引に使う金貨","金",1,1,use("支払いに使った金額だけ手持ちから減る。"),{count:134,color:"gold"}),
    sword,unexamined(") 未鑑定の短剣","片手に装備する短剣",400),
    item(") カッパーメイス","片手に装備するメイス","銅",14,2175,["【攻撃時】","打撃  強度6","打撲を与える。","【薬を塗った武器と矢の命中時】","火炎  強度10","命中した相手に火炎の追加攻撃を与える。","【装備中】","赤外線とテレパシーで周囲を探る。"],
        {attack:6,defense:0,rarity:"エピック",color:"violet",whole:{火炎:2,冷気:3,毒:-2,神聖:4},local:{火炎:4,冷気:4,毒:2,神聖:4},intro:["塗布  残り10回"]}),
    firstAid,mana,antidote,unidentified,
    item(": 水袋","水を浴びるための道具","牛革",5,679,use("体の火を消し、暑さの蓄積を10減らす。","1回で使い切る。")),
    food("黒麦パン","穀物",3,280,36,{耐久:12,筋力:8}),
    food("山梨","生もの",2,140,18,{魅力:10,魔力:6}),
    food("川魚の串焼き","生もの",4,240,42,{知性:16,器用:12}),
    food("獣肉","生もの",3,320,32,{筋力:14,器用:6},1,"生食で食中毒の恐れがある。"),
    item("/ 毒の魔法杖","魔法を蓄えた杖","樫",23,272,use("毒の魔法を放つ。残り回数を1消費する。","【命中時】","毒  強度5","命中した相手に毒がたまる。"),{intro:["残り4/6回"]}),
    item("? 火矢の魔法書（残り3回）","呪文を学ぶ魔法書","紙",28,450,
        use("読み終えると残り回数が1減る。","【読解成功時】","火矢のストックを得る。","【火矢の命中時】","視界内の生物1体に火炎攻撃を与える。"),{waterSensitive:true}),
    item("~ 帰還の巻物","帰還の呪文を記した巻物","紙",18,80,
        use("世界地図で訪問済みの拠点を選ぶ。","【5ターン後】","自分と、同じ階で5歩以内の仲間が拠点へ移る。"),{waterSensitive:true}),
    item("~ 白紙の巻物","白紙の巻物","紙",5,80,use("呪文を書き込める。","知識やメモを書き残す場合は合計10件まで。","【記録を読んだ時】","書き残された知識を学べる。"),{waterSensitive:true}),
    item("+ 旅の手帳（0/50件）","旅の記録を残す手帳","紙",16,240,use("知識やメモを合計50件まで書き込める。","メモは1件240文字まで。","【記録を読んだ時】","書き残された知識を学べる。")),
    item(": 包帯","切り傷の手当てに使う道具","木綿",4,54,use("最も深い切り傷を12点手当てする。","1回で使い切る。")),
    item("{ 杉の矢 8本","弓で放つ矢","杉",8,160,use("弓で射撃するたびに1本使う。","【命中時】","射撃  強度1"),{attack:1}),
    fireOil,
    item("i 松明","周囲を照らす道具","蝋",6,400,use("明かりの残り時間が120ターン延びる。","松明を1本消費する。")),
    item(": 麻ロープ","崖や穴に垂らす道具","麻布",9,595,use("隣の穴や崖から最大6階下まで降りられる。","設置後は何度でも上り下りできる。","【燃えた時】","ロープが消え、つかまっていた生物は落下する。")),
    item(": つるはし","採掘に使う道具","鋼",13,1860,use("隣の岩や鉱脈を削る。坑道では下の階まで掘れる。")),
    potion,
    item(": ショベル","地面を掘る道具","鉄",8,1250,use("足元に竪穴を掘る。梯子は残らない。")),
    item(": 釣り竿","魚を釣る道具","樫",12,520,use("海・川・池の岸から餌を付けて釣る。","一投につき釣り餌を一つ消費する。")),
    food("旅の糧食 ×6","穀物",4,350,48,{耐久:14,器用:10},6)
];
// 入手順は標準の装備順から独立している。比較用に着用中の品と交換候補を用意。
ordinary.forEach((item,i)=>item.acquired=(i*11+7)%ordinary.length+1);
ordinary[0].abilities=[["身かわし","攻撃を避けやすくなる。"]];
sword.abilities=[["オーク狩り","オークへの攻撃力 +15。"]];
ordinary[5].abilities=[["赤外線","熱を持つ生物の姿が見える。"],["テレパシー","周囲の生物の思考を感知する。"]];
// 術式の出自にかかわらず、使う前に同じ場所で範囲と代償を読めるようにする。
function magic(name, shape, mp, stock, range, radius, duration, target, traits, effects, history) {
    const remaining=stock===null?"無制限":"残り"+stock+"回";
    const pages=[
        overview("対象型  "+shape,"消費MP "+mp+"  "+remaining,
            "射程 "+range+"  半径 "+radius+"  持続 "+duration,
            ...(stock===0?["ストックがない。魔法書を読むと補充できる。"]:[]),
            "【対象】",target,"【術の特性】",...traits),
        facts(...effects)
    ];
    if(history)pages.push(record(...history));
    return {...entry(name+(stock===0?"（残り0回）":""),...pages),disabled:stock===0,color:stock===0?"dim":""};
}
const spell=magic("蒼天・祝福の余光の抱擁","霧型",7,12,"5歩","1歩","7ターン","自分と仲間。",
    ["霧に入った時と霧の中にとどまった時に判定する。"],
    ["【霧に入った時】","霧 → 接触 → 祝福の余光  強度13  100%","守護の残り時間を半分譲り、隣の味方を護る。",
        "【霧に連続2ターンとどまった時】","霧 → 滞在 → 守護  32ターン  60%","身体と荷物を守る。範囲を出るまで再判定しない。"],
    ["【開発】","482年  ネメルタ村","夜露葉と青磁の湧水から生まれた。","【先行研究】","480年  灰・夜露葉の霊薬"]);
const spells=[
    spell,
    magic("治癒","自己指定型",4,8,"0歩","0歩","即時","自分の全身・部位・傷のいずれか。",
        ["傷を治して全体HPを回復する。","欠損した部位は再生しない。"],
        ["【発動時】","全体HPを20回復する。","【全身を選んだ時】","各部位を10ずつ回復する。","【部位を選んだ時】","選んだ部位を20回復する。","【傷を選んだ時】","一つの傷を30回復する。"]),
    simple("不明な魔法 #3","まだ一度も使っていない。残り5回。"),
    magic("火矢","単体指定型",4,0,"8歩","0歩","即時","視界内の生物1体。",
        ["火炎の矢を放つ。命中後に黒煙が残る。","命中率 88%  威力10"],
        ["【命中時】","火炎  威力10","【命中後】","半径1歩に黒煙が3ターン残る。","【黒煙を吸った時】","めまい  基礎確率28%"]),
    magic("守護","自己型",4,10,"0歩","0歩","35ターン","自分の身体と荷物。",
        ["すでに守護があれば、残り時間の長い方を使う。"],
        ["【持続中】","全身の各耐性 +10","属性の影響から荷物を守る。"]),
    magic("灯明","自己中心型",2,17,"0歩","12歩","135ターン","自分の周囲。",
        ["明かりと一緒に移動できる。","重ねて使うと残り時間が延びる。"],
        ["【発動時】","明かりの残り時間に135ターン加算する。","【持続中】","周囲を照らし、暗所での視界を広げる。"]),
    magic("鑑定","所持品指定型",3,8,"―","―","即時","所持品か装備中の品を1点。",
        ["未鑑定の品の正体を明らかにする。","未払いの商品は対象外。"],
        ["【発動時】","選んだ品の名称と性能が判明する。"]),
    magic("魔力充填","所持品指定型",4,6,"―","―","即時","手持ちの鑑定済みの魔法杖1本。",
        ["魔法杖の使用回数を回復する。","未払い、満充填、回数無制限の杖は対象外。"],
        ["【発動時】","空きがある分だけ、最大2回分を充填する。"]),
    magic("帰還","地点指定型",6,5,"訪問済み拠点","5歩（同行）","即時","自分と、同じ階で5歩以内の仲間。",
        ["世界地図から訪問済みの拠点を選ぶ。","発動まで5ターン。未払い品があると使えない。"],
        ["【詠唱開始時】","訪れたことのある帰還先を選ぶ。","【5ターン後】","自分と範囲内の仲間が一瞬で移動する。"])
];
const cap = entry("冥府の煙茸",overview("キノコ  ジャングル","生育温度 14～48℃  成熟4日","【注意】","採取中の接触と胞子に注意。加熱しても毒が残る。"),
    facts("【株に触れた時】","分泌液 → 接触 → 激痛  強度2  100%","痛みでめまいを起こす。","【胞子を吸った時】","胞子 → 吸入 → 毒  強度32  100%","体内に毒がたまる。","【食べたとき】","毒  強度12","生でも加熱後でも毒が残る。"),
    section("生態","【繁殖】","胞子で広がる。","繁殖範囲 8  活力7","【栽培】","成熟4日  収量1"));
const menu = (heading, rows) => group(heading, rows.map(([name,info])=>simple(name,info)));
const acts = [
    menu("移動・探索",[["連続歩行","指定した方向に進む。危険を見つけると止まる。"],["調査","視界内の生物や地形を調べる。"],["探す","罠や隠し扉を探す。"],["世界地図","探索した地域と訪れた拠点を確認する。"],["階層図","この建物の階段を確認する。"],["階段を上る","ひとつ上の階へ移動する。"],["階段を下りる","ひとつ下の階へ移動する。"]]),
    menu("持ち物・戦闘",[["持ち物","所持品の一覧を開く。"],["装備","装備を変更する。"],["飲む","ポーションや水を飲む。"],["食べる","持ち物から食べ物を選ぶ。"],["射撃","用意した矢を射る。"],["魔法・技能","使える魔法と技能を調べる。"]]),
    menu("人・街",[["干渉","方向を選び、隣の相手に話しかける。"],["依頼","依頼の進み具合を確認する。"],["祈る","神に祈る。祭壇の上では捧げ物ができる。"]]),
    menu("作業",[["伐採・採掘","対象に合う道具を自動で選ぶ。"],["建築","地形と家具から選ぶ。"],["釣り","釣り竿と餌を使う。"]]),
    menu("記録",[["情報","噂や生物の知識を読む。"],["歴史","世界に残る出来事を読む。"],["ログ","古い記録を読み返す。"]])
];
const samples = {
    inventory:{label:"持ち物",before:"pack-main",title:"持ち物",reserve:"X",meta:"27/27種  "+kg(ordinary.reduce((sum,i)=>sum+i.grams,0)).slice(0,-3)+"/30 kg  速度100  134 G",start:3,
        examples:{"装備補正":sword,"固定品・松明":ordinary[23],"獣肉":ordinary[14],"塗布済み":ordinary[5]},
        groups:[group("所持品",ordinary)],caption:"緑の E は装備中。右下は装備後の比較。全身の値は上昇が緑、低下が赤、部位の増減は黄色。X で詳細、Shift＋S で並べ替え。"},
    actions:{label:"行動",before:"Actions",title:"行動",meta:"全行動と分類",reserve:"F",startGroup:1,
        groups:[group("周囲",[acts[0].rows[1],acts[2].rows[0]]),group("全行動",acts.flatMap(g=>g.rows)),...acts,group("お気に入り",[])],
        caption:"分類も左のページとして扱う。F はお気に入り用に空け、検索結果が空でも戻れる。"},
    magic:{label:"魔法・技能",before:"SpellSkills",title:"魔法・技能",meta:"MP 19/24",detail:1,
        examples:{"生成呪文":spell,"固定・治癒":spells[1],"固定・帰還":spells.at(-1)},
        groups:[group("魔法",spells),
            menu("技能",[["窃盗","足元か隣のマスから、持ち運べる物を盗む。"],["探知","隠し扉や罠を探す。"],["釣り","水辺で魚を釣る。"],["農業","作物の手入れをする。"],["料理","食材を選んで料理する。"],["武器鍛冶","武器の型を選ぶ。"],["防具鍛冶","防具の型を選ぶ。"],["製薬","植物と液体から薬を作る。"],["道具製作","材料を使って道具を作る。"],["製本","魔法書や巻物を作る。"]])],
        caption:"固定の7呪文と生成呪文で、対象や射程の表示位置は共通。未使用の不明な魔法は効能を伏せる。"},
    flora:{label:"植物図鑑",before:"Herbarium",title:"植物図鑑",meta:"採取と栽培",detail:1,
        groups:[group("キノコ",[cap,entry("黄泉霧茸",overview("キノコ。生態は未調査。"),facts("【胞子に触れた時】","胞子 → 接触 → 眠気  強度27  100%","【食べたとき】","毒  強度9")),
            simple("未調査のキノコ","効能と繁殖方法は不明。",{color:"dim"})]),group("薬草",[entry("癒し葉",overview("薬草  草原・森林"),facts("【食べたとき】","治癒  強度6"))])],
        caption:"株に触れた時・胞子を吸った時・食べたときの違いを読む。生態は別の解説にまとめる。"},
    potion:{label:"ポーション",before:"drink-list",title:"飲む",meta:"手持ちの薬",detail:1,
        examples:{"生成薬":potion,"固定・治癒薬":firstAid,"固定・解毒薬":antidote},
        groups:[group("ポーション",[potion,firstAid,mana,antidote,unidentified])],
        caption:"生成薬と固定薬の効能を、飲用・投擲・滞在・武器や矢の命中など、実際に使える方法ごとに表示。"},
    building:{label:"建築",before:"building-catalog",title:"建築",meta:"東のマス",
        groups:[menu("地形",[["木の壁","木材を使って通れない壁を作る。"],["木のドア","通路に開閉できる扉を取り付ける。"],["木の柱","通行を妨げず、上の階を支える。"],["木の床","穴を塞ぎ、上に物を置ける床を作る。"],["木の階段","階をつないで上り下りできるようにする。"]]),
        group("家具",[entry("ベッド",overview("木材と布を用いて寝床を作る。"),facts("【就寝時】","睡眠中の治癒を早める。")),simple("壁掛けたいまつ","壁に取り付け、周囲を照らす。"),simple("防具立て","防具をまとめて着替える。")])],
        caption:"地形と家具を別ページにする。解説が1枚の壁で左右を押しても家具へ移らない。"}
};
