using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void ConstructionActions(Actor teacher, List<Row> menu)
    {
        if (!Smithing.Teacher(g, teacher)) return;
        var lessons = Construction.Plans.Values.Where(p => p.Teachers.Contains(teacher.Facility) &&
            !p.Learned(P)).ToArray();
        if (lessons.Length == 0) return;
        menu.Add(new("建築・家具を教わる", "工法を１つ無料で教わる。材料を集め、野外で [B] → 方向で設置しよう。\n\n" +
            string.Join("、", lessons.Select(p => p.Name)), () =>
                Open(teacher.Name + "の工法    /    建築・家具", lessons.Select(plan =>
                    new Row($"{plan.Glyph}   {plan.Name}", PlanText(plan) + "\n\n[Enter] この工法を教わる",
                        () => Act(() => Construction.Learn(g, teacher, plan.Id)), plan.Color)), () => Meet(teacher)), Gold));
    }

    static string MaterialsFor(BuildingPlan plan) => string.Join("・",
        plan.Choices.Select(p => p.Material.Group switch
        {
            "wood" => "木材",
            "stone" => "石材",
            "metal" => "金属",
            "gem" => "宝石",
            "cloth" => "布",
            "hide" => "皮と鱗",
            var group => group
        }).Distinct());

    string PlanText(BuildingPlan plan, WorkshopPart? material = null)
    {
        string costs = material == null ? $"{MaterialsFor(plan)}から１種 ×{plan.Units}" :
            $"{material.Name} ×{plan.Units}    所持 {Construction.Stock(P, material).Count()}";
        foreach (var extra in plan.Extras)
            costs += $"\n{extra.Part.Name} ×{extra.Amount}    所持 {Construction.Stock(P, extra.Part).Count()}";
        string lesson = plan.IsStorey ? "初めから使える工法" : $"工法を教える店    {Workshops(plan.Teachers)}";
        return $"{plan.Description}\n\n材料\n{costs}\n\n{lesson}";
    }

    void PlacedRows(List<Row> entries, int x, int y)
    {
        var tile = g.At(x, y, P.Z);
        if (Construction.At(g, x, y, P.Z) is { } fixture) entries.Add(BuildingRow(fixture));
        if (tile.BuiltLevel) entries.Add(StoreyRow(x, y));
        if (tile.BridgeMaterial != null) entries.Add(BridgeRow(x, y));
    }

    void ConstructionMenu()
    {
        List<Row> entries = [];
        for (int y = P.Y - 1; y <= P.Y + 1; y++)
            for (int x = P.X - 1; x <= P.X + 1; x++)
                PlacedRows(entries, x, y);
        entries.Add(new("建築する", "方向を選んでから工法と材質を指定する。\n足元は [5] か [.]。\n\n床と階段は初めから作れる。[D] で掘った穴の隣に立ち、[B] で穴の方向を選ぶと下り階段を作れる。", StartBuild, Gold));
        foreach (var plan in Construction.Plans.Values.OrderByDescending(p => p.Learned(P)))
        {
            bool learned = plan.Learned(P);
            string text = learned ? string.Join("\n", plan.Choices.Select(m =>
                $"{Column(m.Name, 22)}{Construction.Stock(P, m).Count()} / {plan.Units} 個    {SupplyPlace(m)}")) :
                "店主の隣で [T] → 建築・家具を教わる。";
            entries.Add(new($"{(learned ? "習得済" : "未習得")}   {plan.Glyph}   {plan.Name}",
                PlanText(plan) + "\n\n" + text, learned ? StartBuild : null, learned ? Paper : Dim));
        }
        Open($"家具と工法    /    {Game.LevelName(P.Z)}    /    道具製作 Lv {Talents.Level(P, Talent.道具製作)}",
            entries, footer: "[T] 工法を学ぶ    [D] 採掘    [B] 建築");
    }

    void BuildAt(int x, int y)
    {
        var entries = new List<Row>();
        int previous = -1;
        foreach (var plan in Construction.Plans.Values.Where(p => p.Learned(P)))
        {
            foreach (var part in plan.Choices)
            {
                bool last = P.LastPlan == plan.Id && P.LastMaterial == part.Id;
                if (!last && !Construction.Stock(P, part).Any()) continue;
                string reason = Construction.Requirements(g, plan, part, x, y);
                int minutes = Fieldwork.BuildTime(P, plan, part) * 5;
                bool down = plan.Kind == BuildingKind.Stairs && g.At(x, y, P.Z).Open;
                string action = plan.Kind != BuildingKind.Stairs ? "この場所に設置する" :
                    down ? "下り階段を作る" : "上り階段を作る";
                string label = $"{(down ? '>' : plan.Glyph)}   {Column(part.Material.Name + "の" + plan.Name, 27)}" +
                    (reason == "" ? $"{minutes,3} 分" : "設置不可");
                if (last) previous = entries.Count;
                entries.Add(new(label, PlanText(plan, part) + $"\n\n作業時間    {minutes} 分\n" +
                    (reason == "" ? $"[Enter] {action}。負傷すると中断。" : reason),
                    reason == "" ? () => Act(() => Fieldwork.Build(g, plan, part, x, y), false) : null,
                    reason == "" ? plan.Color : Dim));
            }
        }
        PlacedRows(entries, x, y);
        if (entries.Count == 0)
            entries.Add(new("使える材料がない", "床と階段は木材・石材・金属で作れる。[2] で必要な材料を確認しよう。\nほかの工法は店主に [T] で教わる。", ConstructionMenu, Gold));
        int selected = previous >= 0 ? previous : entries.FindIndex(r => r.Choose != null);
        Open($"建築    /    {Game.LevelName(P.Z)}    /    {Bearing(x, y)}", entries,
            selected: selected, footer: "作業時間はゲーム内の時間");
    }

    Row StoreyRow(int x, int y)
    {
        int z = P.Z;
        var tile = g.At(x, y, z);
        bool near = P.Distance(x, y) <= 1;
        var (glyph, target) = tile.StairAbove != null ? ('<', "上り階段") :
            tile.StairBelow != null ? ('>', "下り階段") : ('.', "床");
        string name = Storeys.Name(tile);
        string warning = WorkSite(x, y, z) + $"{name}を解体する。\n" +
            "床や階段がなくなると、落下や上階の崩落の恐れがある。\n" + FlowRisk(x, y, z);
        string detail = Storeys.Description(tile) + "\n\n" + (near ? $"[Enter] {target}を解体する" : "足元か隣で [2] を押そう。");
        return new($"設置済    {glyph}   {name}  {Bearing(x, y)}", detail, near ?
            () => Confirm(target + "を解体する", warning,
                () => Act(() => Storeys.Remove(g, x, y, z)), ConstructionMenu)
            : null, glyph == '.' ? Gold : Aqua);
    }

    Row BridgeRow(int x, int y)
    {
        int z = P.Z;
        var tile = g.At(x, y, z);
        bool near = P.Distance(x, y) <= 1;
        string name = Bridges.Name(tile);
        string warning = WorkSite(x, y, z) + $"この１マスの{name}を壊す。材料は戻らない。";
        if (Construction.At(g, x, y, z) is { } work)
        {
            string above = work.Support == null ? work.Name : $"{work.Support.Name}と{work.Name}";
            warning += $"\n{above}も壊れる。" + (work.Suits.Count > 0 ? "防具はその場に落ちる。" : "");
        }
        if (tile.BuiltSteps)
            warning += "\nこのマスにつながる階段も壊れる。";
        warning += "\n橋の上の生き物は巻き込まれる。上の建物にも崩落の危険がある。";
        warning += tile.UnderBridge switch
        {
            Terrain.Lava => "\n下には溶岩がある。",
            Terrain.Water or Terrain.Sea or Terrain.Fall => "\n水に落ちて溺れる恐れがある。",
            _ => "\n下の階へ落下する恐れがある。"
        };
        if (near && (P.Distance(x, y) == 0 ? P : g.Occupant(x, y, z)) is { } victim)
            warning += "\n橋の上    " + (victim == P ? "あなた" : victim.DisplayName(g));
        string description = Bridges.Description(tile) + "\n\n" + (near ? "[Enter] 橋を壊す\n" + warning : "足元か隣で [2] を押そう。");
        return new($"=   {name}  {Bearing(x, y)}", description, near ?
            () => Confirm("橋を壊す", warning,
                () => Act(() => P.Distance(x, y, z) <= 1 && Bridges.Break(g, x, y, z)), ConstructionMenu)
            : null, Bridges.Color(tile.BridgeMaterial));
    }

    Row BuildingRow(Furnishing f)
    {
        bool near = P.Distance(f.X, f.Y, f.Z) <= 1;
        string hint = near ? "[Enter] 利用・解体" : "足元か隣で [2] を押そう。";
        string detail = f.Plan.Kind == BuildingKind.Rack ? $"\n掛けている防具    {f.Suits.Count} 点    {Sharing.Status(f.Shared)}" : "";
        if (f.Support != null) detail += "\n取り付け先    " + f.Support.Name;
        return new($"設置済    {f.Glyph}   {f.Name}  {Bearing(f.X, f.Y)}", f.Plan.Description + detail + "\n\n" + hint,
            near ? () => FurnitureOptions(f) : null, f.Color);
    }

    void FurnitureOptions(Furnishing f)
    {
        List<Row> entries = [];
        if (f.Plan.Kind == BuildingKind.Bed)
            entries.Add(new("ベッドで眠る", f.Plan.Description + "\n\n時間は進む。敵が近いと危険。", () => RestOptions(false), Moss));
        if (f.Plan.Kind == BuildingKind.Rack)
        {
            string outfit = "部位   身に着けている防具 → 防具立て\n" +
                string.Join('\n', Construction.Slots.Select(slot =>
                    $"{Gear.Label(slot)}    {Gear.At(P, slot)?.Name ?? "なし"} → {f.Suits.GetValueOrDefault(slot)?.Name ?? "なし"}"));
            if (f.Suits.ContainsKey(WearSlot.Shield) && Hands.Restriction(P, WearSlot.Shield) is { } reason)
                entries.Add(new("防具を一括交換    左手が使えない", reason + "\n盾を先に取れば、残りの防具を交換できる。\n\n" + outfit, null, Dim));
            else entries.Add(new("防具を一括交換", outfit + "\n\n空き部位を含む６か所をまとめて交換する。武器と装飾品はそのまま。盾を持つには左手を空けよう。",
                () => Act(() => Construction.Swap(g, f)), Moss));
            foreach (var (slot, item) in f.Suits)
                entries.Add(new($"取る    {Gear.Label(slot)}   {item.Name}", "持ち物へ戻す。\n\n" + outfit,
                    () => Act(() => Construction.Take(g, f, slot)), Gold));
            foreach (var item in P.Bag.Where(Construction.Wearable))
            {
                var slot = Gear.Slot(item);
                bool empty = !f.Suits.ContainsKey(slot);
                entries.Add(new($"掛ける  {Gear.Label(slot)}   {item.Name}", (empty ? "持ち物から防具立てに移す。" :
                    "同じ部位の防具を先に取ろう。") + "\n\n" + outfit,
                    empty ? () => Act(() => Construction.Hang(g, f, item)) : null, empty ? Paper : Dim));
            }
        }
        if (Sharing.Owned(g, f)) entries.Add(SharingRow(f.Shared, () => Sharing.Toggle(g, f)));
        if (f.Plan.Interval > 0)
        {
            bool ready = g.Turn >= f.NextUse;
            entries.Add(new(ready ? "力を借りる" : $"再使用まで {f.NextUse - g.Turn} ターン", f.Plan.Description,
                ready ? () => Act(() => Construction.Activate(g, f)) : null, ready ? Aqua : Dim));
        }
        entries.Add(new("解体する", f.Plan.Description + "\n\n" + DismantleNote(f), f.Suits.Count == 0 ?
            () => ConfirmDismantle(f, () => FurnitureOptions(f)) : null, Coral));
        Open($"{f.Glyph}   {f.Name}    /    {Bearing(f.X, f.Y)}", entries, ConstructionMenu);
    }

    string DismantleNote(Furnishing f)
    {
        int salvage = f.Plan.Units / 2;
        string note = f.Suits.Count > 0 ? "先に防具をすべて取ろう。" :
            salvage == 0 ? "材料は戻らない。" : $"{Workshop.Parts[f.MaterialId].Name}が{salvage}個戻る。";
        if (f.Support != null) note += "\n取り付け先の壁は残る。";
        if (f.Plan.Kind is BuildingKind.Wall or BuildingKind.Pillar)
            note += "\n支えを失った上階が崩落する恐れがある。\n" + FlowRisk(f.X, f.Y, f.Z);
        return WorkSite(f.X, f.Y, f.Z) + note;
    }

    void ConfirmDismantle(Furnishing f, Action cancel) =>
        Confirm(f.Name + "を解体する", DismantleNote(f), () => Act(() => Construction.Dismantle(g, f)), cancel);
}
