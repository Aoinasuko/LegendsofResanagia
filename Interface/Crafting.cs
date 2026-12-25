using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    static string Workshops(IEnumerable<Facility> shops) => string.Join("・", shops.Select(x => Facilities[(int)x]));

    string Workbench(WorkshopPart bench) =>
        $"{bench.Name}    {(Smithing.Available(g, bench) ? "利用可能" : "近くにない")}\n借りられる店    {Workshops(bench.Shops!)}";

    void CraftMenu()
    {
        string level(Talent t) => $"Lv {Talents.Level(P, t),2}";
        const string gathering = "\n\n商品棚で [G]、店主に [T] で支払い。材料は容器から取り出して使う。";
        string forge = "鍛冶屋に [T] で製法を教わり、材質を選んで鍛える。必要な作業台は材質によって変わる。" + gathering;
        string bind = "魔法店で習った写し方か、習得済みの呪文が必要。術式を教わっただけでは唱えられない。";
        var benches = Workshop.Benches.Values.Where(b => Smithing.Available(g, b)).Select(b => b.Name).ToArray();
        Open("製作    /    " + (benches.Length == 0 ? "付近に作業台なし" : string.Join("・", benches)), [
            new($"料理        {level(Talent.料理)}", "焚火や旅鍋で食材を焼く。調味料を試すか、土地の人に聞いて料理を覚えよう。\n\n解体や採集もここから行える。", CookingMenu, Sun),
            new($"栽培・採取  {level(Talent.農業)}", "草原や村で草木やキノコを採取。市場で種を買うこともできる。\n\n生育に適した場所で種をまき、水を与えて収穫しよう。", FarmingMenu, Moss),
            new("液体の採取", "水辺で水をくみ、木から樹液、朝の草地から露を採れる。市場や魔法店でも調薬用の液体を買える。", GatherLiquids, Aqua),
            new("植物図鑑", "世界の植物・作物・キノコを調べる。適温、自生地、摂取や接触の危険、薬と呪文への利用を確認できる。", () => Herbarium(), Moss),
            new($"武器鍛冶    {level(Talent.武器鍛冶)}", forge, () => Patterns(Kind.Weapon), Gold),
            new($"防具鍛冶    {level(Talent.防具鍛冶)}", forge, () => Patterns(Kind.Armor), Gold),
            new($"製薬        {level(Talent.製薬)}", "調薬台で回復薬や、矢に塗る薬液を作る。市場や魔法店で教わるか、対応する呪文を覚えよう。" + gathering, () => Plans(Kind.Potion), Moss),
            new($"道具製作    {level(Talent.道具製作)}", "簡易バッグ、耐水鞄、箱、松明、看板や檻。店主から教わるか、対応する呪文を覚えよう。" + gathering, () => Plans(Kind.Tool), Moss),
            new($"製本        {level(Talent.製本)}    魔法書", bind + "\n\n紙・インク・生地を使う。完成した本を読むと術を学べる。" + gathering, () => Plans(Kind.Book), Aqua),
            new($"製本        {level(Talent.製本)}    巻物", bind + "\n\n紙とインクを使う。巻物を読むと一度だけ発動する。" + gathering, () => Plans(Kind.Scroll), Aqua),
            new("伐採・採掘", "[D] の後に伐採・採掘する方向を選ぶ。[5] か [.] は足元。", StartDig, Gold),
            new("精錬と地質図鑑", "[1] 鉱脈の分布を調べる。掘り出した鉱石を金床で精錬する。", MiningMenu, Gold),
            new("建築と家具", "[B] で方向を指定し、壁や扉、家具を設置する。[2] で家具の使用や解体、工法の確認。", ConstructionMenu, Gold),
            new("装備を解体する", "使わない装備を元の材質に戻す。未鑑定品、未払い品、装着中の品、ユニーク品は対象外。", SalvageMenu),
            new("作業台を探す・設置する", "店主が働いている店の設備は無料。買った作業台も地面に設置すれば、足元か隣で使える。[G] で回収。", StationMenu)
        ]);
    }

    void StationMenu() => Open("作業台    /    周囲と持ち物", Workshop.Benches.Values.Select(bench =>
    {
        var owned = P.Bag.Find(i => i.BaseId == "bench-" + bench.Id && !Markets.Unpaid(i));
        var active = Smithing.Available(g, bench);
        string use = owned != null ? "携帯中  [Enter] 設置" : active ? "利用可能" : "未所持";
        return new Row(Column(bench.Name, 18) + use, Workbench(bench) + $"\n販売店    {Facilities[(int)bench.Shops![0]]}\n\n" +
            "野外では作業台を地面に置いて使う。戻すには足元で [G]。",
            owned == null ? null : () => Act(() => Society.Drop(g, owned)), active ? Moss : owned != null ? Gold : Dim);
    }), CraftMenu);

    void SmithingLesson(Actor a, List<Row> menu)
    {
        if (!Smithing.Teacher(g, a)) return;
        if (a.Facility == Facility.Smith)
        {
            foreach (var kind in new[] { Kind.Weapon, Kind.Armor })
            {
                string label = kind == Kind.Weapon ? "武器" : "防具";
                var lessons = Smithing.Patterns(g, kind).Where(i => !P.Blueprints.Contains(i.BaseId)).ToList();
                if (lessons.Count == 0) continue;
                menu.Add(new($"{label}の製法を教わる    {lessons.Count} 種", "工房に伝わる製法を一つ覚える。[Shift+F] から製作。", () =>
                    Open(a.Name + "    /    " + label + "の製法", lessons.Select(i =>
                        new Row(ItemDefinitions.All[i.BaseId].Name, PatternNotes(i),
                            () => Act(() => Smithing.Learn(g, a, i.BaseId)), Gold)), () => Meet(a)), Gold));
            }
        }
        foreach (var skill in new[] { Talent.製薬, Talent.道具製作, Talent.製本 })
        {
            var choices = Discipline.Plans(g).Where(r => r.Skill == skill && Smithing.Teaches(a, r) &&
                !Smithing.Knows(P, r)).DistinctBy(r => r.Lesson).OrderByDescending(HasHerb).ToArray();
            if (choices.Length == 0) continue;
            string hint = skill == Talent.製本 ? "魔法書と巻物の写し方を一度に覚える。唱えるには完成した本を読もう。" :
                "一つ選んで製法を覚える。作業台と材料があれば [Shift+F] で作れる。";
            menu.Add(new($"{skill}を教わる    {choices.Length} 種", hint, () =>
                Open(a.Name + "    /    " + skill, choices.Select(r =>
                    new Row(r.Binding ? r.Spell + "の写し方" : r.Name, hint + "\n\n" + PlanNotes(r),
                        () => Act(() => Smithing.Learn(g, a, r.Id)), Aqua)), () => Meet(a)), Aqua));
        }
    }

    string PatternNotes(Item pattern)
    {
        var def = ItemDefinitions.All[pattern.BaseId];
        string stations = string.Join("・", def.Materials.Select(m => Workshop.Benches[Workshop.Parts[m.Id].Bench].Name).Distinct());
        return $"{pattern.Year}年の工房の製法\n「{pattern.Name}」\n{pattern.Recipe}\n\n" +
            $"{def.Effect}の基礎値    {def.Power}\n必要素材    同じ材質で {Smithing.Units(def)} 個\n作業台    {stations}\n\n" +
            (P.Blueprints.Contains(def.Id) ? "[Enter] 材質を選ぶ" : "鍛冶屋に [T] で教わる。");
    }

    void Patterns(Kind kind)
    {
        string title = kind == Kind.Weapon ? "武器鍛冶" : "防具鍛冶";
        Open(title + "    /    工房の製法", Smithing.Patterns(g, kind).OrderByDescending(i => P.Blueprints.Contains(i.BaseId)).Select(i =>
        {
            bool known = P.Blueprints.Contains(i.BaseId);
            return new Row(Column(ItemDefinitions.All[i.BaseId].Name, 24) + (known ? "習得済" : "未習得"),
                PatternNotes(i), () => ForgeMenu(i), known ? Gold : Dim);
        }), CraftMenu);
    }

    void ForgeMenu(Item pattern, int selected = 0)
    {
        var def = ItemDefinitions.All[pattern.BaseId];
        var skill = pattern.Kind == Kind.Weapon ? Talent.武器鍛冶 : Talent.防具鍛冶;
        int level = Talents.Level(P, skill);
        int need = Smithing.Units(def);
        bool known = P.Blueprints.Contains(def.Id);
        var entries = def.Materials.Select(mat =>
        {
            var part = Workshop.Parts[mat.Id];
            var bench = Workshop.Benches[part.Bench];
            int count = Smithing.Supply(P, part).Count();
            bool enough = count >= need;
            bool ready = known && enough && Smithing.Available(g, bench);
            string info = Workbench(bench) + $"\n{part.Name}    {count} / {need} 個\n\n" +
                $"基礎 {def.Effect} {def.Power}    材質補正 {Signed(def.Modifier(mat))}\n{mat.Properties}\n\n" +
                ForgeEffect(level) + $"\n伝承    {pattern.Year}年「{pattern.Name}」\n\n" +
                (!known ? "鍛冶屋で [T] を押し、製法を教わろう。" : !enough ? "鍛冶屋の棚か装備の解体で材料を集めよう。" :
                    ready ? "[Enter] この材質で鍛える" : "作業台の隣で鍛えられる。");
            return (Count: count, Ready: ready, Text: info, Mat: mat);
        }).OrderByDescending(e => e.Count).ThenByDescending(e => e.Ready);
        Open($"{skill} Lv {level}    /    {def.Name}の材質    /    所持数・必要数", entries.Select((e, n) =>
            new Row(Column(def.FullName(e.Mat, 0), 30) + $"{e.Count,2} / {need}", e.Text,
                !e.Ready ? null : () => Confirm("この材質で鍛える    /    " + def.FullName(e.Mat, 0), e.Text,
                    () => Act(() => Smithing.Forge(g, pattern, e.Mat)), () => ForgeMenu(pattern, n)),
                e.Ready ? Gold : e.Count > 0 ? Paper : Dim)), () => Patterns(pattern.Kind));
    }

    bool HasHerb(CraftPlan plan) => plan.Research is { Spell: false } &&
        Smithing.Supply(P, plan.Costs[0].Part).Any();

    string PlanNotes(CraftPlan r)
    {
        string costs = string.Join("\n", r.Costs.Select(c =>
            Column(c.Part.Name, 19) + $"{Smithing.Supply(P, c.Part).Count(),2} / {c.Amount}    " +
            SupplyPlace(c.Part)));
        var result = Smithing.Product(P, r, g.Year);
        string effect = result.Kind == Kind.Container ? $"収納 {result.Power} 個" + (result.Waterproof ? "    耐水" : "") :
            Society.Describe(result);
        string source = P.Blueprints.Contains(r.Lesson) ? "教わった製法" :
            r.Spell.Length == 0 ? $"{Workshops(r.Teachers)}の店主に教わる。" :
            KnowsSpell(r.Spell) ? $"習得した呪文「{r.Spell}」を応用" : $"{(r.Binding ? "この術を使える魔法店の店主" : Workshops(r.Teachers))}に教わるか、\n呪文「{r.Spell}」を覚える。\n不明な魔法は一度唱えてから応用できる。";
        if (r.Research is { } f) source = $"{f.Year}年    {g.Site(f.SiteId)?.Name}の研究\n" + source;
        return $"{source}\n{Workbench(r.Bench)}\n\n材料              所持/必要  入荷先\n{costs}\n\n完成品    Lv {result.Level}\n{effect}";
    }

    void Plans(Kind kind, int selected = 0)
    {
        bool Include(CraftPlan p) => kind == Kind.Tool ? p.Skill == Talent.道具製作 : p.Kind == kind;
        var choices = Discipline.Plans(g, kind == Kind.Tool ? null : kind).Where(Include)
            .OrderByDescending(p => Smithing.Knows(P, p)).ThenByDescending(HasHerb).ToArray();
        string label = kind == Kind.Tool ? "道具製作" : kind == Kind.Book ? "魔法書" : kind == Kind.Scroll ? "巻物" : "製薬";
        Open(label + "    /    製法一覧", choices.Select((plan, index) =>
        {
            bool known = Smithing.Knows(P, plan);
            bool station = Smithing.Available(g, plan.Bench);
            bool supplies = plan.Costs.All(c => Smithing.Supply(P, c.Part).Count() >= c.Amount);
            bool ready = known && station && supplies;
            string tag = !known ? "未習得" : !station ? "作業台なし" : !supplies ? "材料不足" : "製作可";
            string text = PlanNotes(plan);
            return new Row(Column(plan.Name, 34) + tag, text, !ready ? null :
                () => Confirm(plan.Name + "を作る", text, () => Act(() => Smithing.Craft(g, plan.Id)), () => Plans(kind, index)),
                ready ? Moss : known ? Paper : Dim);
        }), CraftMenu, selected);
    }

    void SalvageMenu()
    {
        var items = P.Bag.Where(Smithing.Salvageable);
        Open("装備の解体", items.Select(i =>
        {
            var part = Workshop.Parts[i.MaterialId];
            var bench = Workshop.Benches[part.Bench];
            string text = Workbench(bench) + $"\n\n{part.Name} × {Smithing.Yield(i)} を回収する。\n装備は失われる。\n\n" + ItemText(i);
            return new Row(i.Name, text, Smithing.Available(g, bench) ?
                () => Confirm("解体する    /    " + i.Name, text, () => Act(() => Smithing.Salvage(g, i)), SalvageMenu) : null, Hue(i));
        }), CraftMenu);
    }
}
