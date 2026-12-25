using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void GuildMenu()
    {
        if (P.Z != 0 || Local is not { IsTown: true } town)
        {
            g.Log("ギルドの支部は街や村の中から訪問できる。");
            return;
        }
        if (Justice.Wanted(g, town.Id))
        {
            g.Log("手配書を見た支部の職員に追い返された。");
            return;
        }
        var branches = Guilds.Branches(g, town).Select(b =>
        {
            var rule = Guilds.Rules[b.Guild];
            string description = rule.Service switch
            {
                GuildService.Training => $"武器を選んで熟練度を得やすくする。\n\n1 回 {rule.Fee} G    {rule.Turns} ターン有効\n重ねて受講できる。",
                GuildService.Magic => $"{rule.Stock} 種の術からなる魔法書と巻物を扱う。\n\n在庫 {b.Goods.Count} 点    {DeliveryText(b)}\n取り寄せ料 {rule.Fee} G。品代は入荷後に支払う。",
                _ => $"手持ちの品を査定し、盗品も買い取る。未払い品は対象外。\n\n奴隷の取引も行う。仲介料は 1 人 {rule.Fee} G。"
            };
            void Visit()
            {
                switch (rule.Service)
                {
                    case GuildService.Training: TrainingHall(b, rule); break;
                    case GuildService.Magic: SpellHall(b, rule); break;
                    case GuildService.Fence: ThievesHall(b, rule); break;
                }
            }
            return new Row(rule.Name, description, Visit,
                rule.Service == GuildService.Training ? Gold : rule.Service == GuildService.Magic ? Sky : Lilac);
        }).ToList();
        if (branches.Count == 0) branches.Add(new("支部なし", "この集落にはギルドの支部がない。別の街で探そう。"));
        Open($"ギルド支部    /    {town.Name}    /    {P.Gold} G", branches,
            null, 0, "[Enter] 支部に入る   [Esc] 旅に戻る");
    }

    string DeliveryText(Branch b) => $"次の入荷まで {Math.Max(0, b.Delivery - Markets.Date(g))} 日";

    void TrainingHall(Branch b, GuildRule rule)
    {
        var choices = ItemDefinitions.All.Values.Where(d => d.Kind == Kind.Weapon).Select(weapon =>
        {
            int level = Society.WeaponLevel(P, weapon.Id);
            int rate = Guilds.PracticeBonus(g, P, weapon.Id) + 1;
            decimal gain = SkillDefinitions.Weapon(weapon.Id)!.For(P).Rate / 100m;
            var terms = P.Lessons.Where(l => l.WeaponId == weapon.Id && l.End > g.Turn)
                .OrderBy(l => l.End).Select(l => l.End - g.Turn).ToList();
            string active = terms.Count == 0 ? "受講なし" :
                $"有効な指導 {terms.Count} 回分。次の終了まで {terms[0]} ターン。";
            string details = $"現在の熟練度   Lv {level}\n{active}\n\n" +
                (level == Society.MaxWeaponLevel ? "最高レベルに到達した。" :
                $"受講料   {rule.Fee} G     期間   {rule.Turns} ターン\n" +
                $"1 回の使用で得る熟練度    {gain * rate:0.##} 点 → {gain * (rate + 1):0.##} 点\n\n" +
                "同じ種類なら違う素材の武器にも有効。\n重ねて受講すると、各回の期限まで効果が続く。");
            return new Row($"{Column(weapon.Name, 12)}Lv {level,2}     {rate,2} 倍", details,
                level >= Society.MaxWeaponLevel ? null : () => Act(() => Guilds.Train(g, b, weapon)), rate > 1 ? Gold : Paper);
        });
        Open($"{rule.Name}    /    武器の訓練    /    {P.Gold} G", choices, GuildMenu, 0,
            $"[Enter] {rule.Fee} G で受講");
    }

    string SpellUse(string effect) => Discipline.Spell(g, effect) is { } f ? Arcana.Summary(g, f) : effect switch
    {
        "火矢" => "火炎の矢で攻撃。習得後は視界内 8 歩までの相手を選び、巻物は近くの敵を狙う。",
        "治癒" => "全身・部位・個々の傷を選んで治療。自然に治らない傷にも有効。",
        "灯明" => "明かりを灯して夜間や地下の視界を広げる。術の強さで持続時間が延びる。",
        "守護" => "一時的に全身の耐性を 10 段階上げ、煙や荷物の損傷を防ぐ。",
        "鑑定" => "未鑑定品の正体と性能を明かす。巻物なら荷物の先頭の未鑑定品が対象。",
        _ => Spellcraft.Details(effect)
    };

    void SpellHall(Branch b, GuildRule rule, int tab = 0)
    {
        string[] names = ["販売中", "魔法書を注文", "巻物を注文"];
        string pending = b.Order == "" ? "" : $"   予約中  {b.Order}の{(b.Requested == Kind.Book ? "魔法書" : "巻物")}";
        string timing = DeliveryText(b) + pending;
        string Learned(string spell) => !SpellKnowledge.Unknown(P, spell) && P.SpellRanks.TryGetValue(spell, out int rank)
            ? $"習得済み   強さ {rank}" : "未習得";
        var choices = new List<Row>();
        if (tab == 0)
        {
            foreach (var item in b.Goods)
            {
                string use = item.Kind == Kind.Book ?
                    $"読める回数    残り {item.ReadsLeft} / {item.MaxReads} 回\n{ReadingNotes(item)}[I] で読み、[K] で唱える。" :
                    "[I] で一度だけ使える。MP は消費しない。";
                var details = $"{timing}\n\n{Learned(item.Effect)}    今回の強さ {item.Power}\n{use}\n\n" +
                    (item.Formula is { Spell: true } f ? Arcana.Summary(g, f, item.Power) : SpellUse(item.Effect)) + $"\n\n重量  {Inventory.Kg(item.Weight)}";
                choices.Add(new($"{Column(item.Name, 32)}{item.Price,3} G", details, () => Act(() => Guilds.Buy(g, b, item)), Hue(item)));
            }
            if (choices.Count == 0) choices.Add(new("売り切れ", timing + "\n\n[Tab] で次の入荷を予約できる。"));
        }
        else
        {
            Kind kind = tab == 1 ? Kind.Book : Kind.Scroll;
            foreach (string spell in Guilds.Catalogue(g))
            {
                string terms = b.Order == "" ?
                    $"予約料 {rule.Fee} G。支部ごとに 1 点まで。\n強さと品代は入荷時に決まる。品代は別途必要。" :
                    "この支部では予約済み。\n入荷後に次の注文を受け付ける。";
                string details = $"{timing}\n\n{terms}\n\n{Learned(spell)}\n{SpellUse(spell)}";
                choices.Add(new(spell + (kind == Kind.Book ? "の魔法書" : "の巻物"), details,
                    b.Order == "" ? () => Act(() => Guilds.Order(g, b, spell, kind)) : null,
                    spell == b.Order && kind == b.Requested ? Gold : b.Order == "" ? Sky : Dim));
            }
        }
        Open($"{rule.Name}    /    {names[tab]}    /    {P.Gold} G", choices, GuildMenu, 0,
            "[Tab] 在庫 / 魔法書を注文 / 巻物を注文", () => SpellHall(b, rule, Cycle(tab + TabStep, 3)));
    }

    void ThievesHall(Branch b, GuildRule rule, bool captives = false)
    {
        void Back() => ThievesHall(b, rule, captives);
        var choices = new List<Row>();
        if (!captives)
        {
            foreach (var item in P.Bag.Where(i => !Markets.Unpaid(i) && i.Kind != Kind.Blood && i.Contents.Count == 0)
                         .OrderByDescending(i => i.Stolen))
            {
                int value = Guilds.Value(item);
                string details = $"{value} G でギルドに売却する。\n\n" + ItemText(item, true);
                choices.Add(new($"{Markets.Tag(item)}{item.Label}   {value} G", details, () =>
                    Confirm(item.Label + "を売る", details, () => Act(() => Guilds.Fence(g, b, item)), Back), Hue(item)));
            }
            if (choices.Count == 0)
                choices.Add(new("売れる品がない", "盗品も査定する。未払い品、竜の証、中身の入った容器は対象外。"));
        }
        else
        {
            foreach (var person in b.People.Where(Family.Adult))
            {
                int basePrice = Guilds.Price(person);
                int total = basePrice + rule.Fee;
                string details = $"{person.Species}    {person.Age} 歳    {Family.SexName(person.Sex)}\n{person.Description}\n\n" +
                    (CreatureLore.Certain(g, person) ? $"攻撃 {person.Attack + Society.Attack(person)}   防御 {person.Defense + Society.Defense(person)}    速度 {Sim.Speed(person)}\n最大 HP 合計 {person.MaxHp.Sum()}\n\n" : "") +
                    $"価格 {basePrice} G   仲介料 {rule.Fee} G\n合計 {total} G\n\n" +
                    "購入後は隣に現れる。待遇が悪ければ反乱を起こす。管理は [P → 捕虜と待遇]。\n\n" + DeliveryText(b);
                choices.Add(new($"{person.Name}    {total} G", details, () =>
                    Confirm(person.Name + "を購入する", details, () => Act(() => Guilds.Purchase(g, b, person)), Back), Gold));
            }
            if (choices.Count == 0) choices.Add(new("取引できる相手がいない", DeliveryText(b)));
        }
        Open($"{rule.Name}    /    {(captives ? "奴隷の取引" : "品物の買取")}    /    {P.Gold} G", choices,
            GuildMenu, 0, "[Tab] 買取 / 奴隷の取引", () => ThievesHall(b, rule, !captives));
    }
}
