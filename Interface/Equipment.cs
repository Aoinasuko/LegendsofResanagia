using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    void AddEquipActions(List<Row> actions, Item item, int index)
    {
        string details = ItemText(item, true);
        if (!P.Bag.Contains(item))
        {
            actions.Add(new($"装備を外す    {Gear.SlotLabel(P, item)}", details, () => Act(() => Society.Unequip(g, item))));
            return;
        }
        void Option(string name, WearSlot slot)
        {
            if (Hands.Restriction(P, slot, item) is { } reason)
            {
                actions.Add(new(name + "    欠損のため不可", reason + "\n\n" + details, null, Dim));
                return;
            }
            string previous = Gear.At(P, slot) is { } old ? "\n\n交換する装備    " + old.Label : "";
            actions.Add(new(name, details + previous, () => TryItem(item, () => Society.Equip(g, item, slot)), Hue(item)));
        }
        switch (Gear.Slot(item))
        {
            case WearSlot.MainHand when !Gear.TwoHands(item):
                Option("右手に持つ", WearSlot.MainHand);
                Option("左手に持つ", WearSlot.OffHand);
                break;
            case WearSlot.Ring:
                Option("右の指にはめる", WearSlot.Ring);
                Option("左の指にはめる", WearSlot.LeftRing);
                break;
            case WearSlot.Pet:
                actions.Add(new("ペットに着せる", details + "\n\n動物の仲間の隣で使う。", () =>
                    Open("着せる相手", NearbyPets().Select(pet => new Row(pet.Name,
                        Profile(pet) + "\n\n現在の装備    " + (Gear.At(pet, WearSlot.Pet)?.Label ?? "なし"),
                        () => TryItem(item, () => Society.Equip(g, item, WearSlot.Pet, pet)))), () => ItemMenu(item, index))));
                break;
            default:
                Option("装備する    " + Gear.SlotLabel(P, item), Gear.Slot(item));
                break;
        }
    }

    IEnumerable<Actor> NearbyPets() => g.Actors.Where(a => a.Alive && a.Companion && a.Role == Role.Animal && a.Distance(P) <= 1 && !Perception.Hidden(g, a));

    static bool FitsSlot(Item item, WearSlot slot) => !Markets.Unpaid(item) && item.Kind is Kind.Armor or Kind.Weapon &&
        (Gear.Slot(item) == slot || slot == WearSlot.OffHand && item.Kind == Kind.Weapon && !Gear.TwoHands(item) ||
            slot == WearSlot.LeftRing && Gear.Slot(item) == WearSlot.Ring);

    void ChangeGear(WearSlot slot, Actor wearer, int index)
    {
        Actor? pet = wearer == P ? null : wearer;
        var choices = new List<Row>();
        if (Gear.At(wearer, slot) is { } current)
            choices.Add(new("外す    " + current.Label, ItemText(current, true),
                () => Act(() => Society.Unequip(g, current, pet)), Dim));
        foreach (var item in P.Bag.Where(i => FitsSlot(i, slot)))
        {
            if (Hands.Restriction(wearer, slot, item) is { } reason)
                choices.Add(new(item.Label + "    装備不可", reason + "\n\n" + ItemText(item, true), null, Dim));
            else choices.Add(new(item.Label, ItemText(item, true), () => TryItem(item, () => Society.Equip(g, item, slot, pet)), Hue(item)));
        }
        if (choices.Count == 0) choices.Add(new("装備できる品がない", "この部位に合う装備を持ち物に用意しよう。未鑑定でも使える。"));
        Open($"{wearer.Name}    /    {Gear.Label(slot)}を変更", choices, () => Equipment(index: index));
    }

    void Equipment(int tab = 0, int index = 0)
    {
        var pages = new[] { "装備一覧", "武器の熟練度", "装備による耐性" };
        var entries = new List<Row>();
        if (tab == 0)
        {
            void SlotRow(Actor wearer, WearSlot slot)
            {
                var item = Gear.At(wearer, slot);
                string label = wearer == P ? Gear.Label(slot) : "獣  " + wearer.Name;
                if (item == null && Hands.Restriction(wearer, slot) is { } reason)
                {
                    entries.Add(new($"{label}    欠損のため装備不可", reason, null, Dim));
                    return;
                }
                string empty = slot switch
                {
                    WearSlot.OffHand or WearSlot.Shield when Gear.TwoHands(P.Weapon) => "両手武器を使用中",
                    WearSlot.Shield when Gear.At(P, WearSlot.OffHand) != null => "左手に武器を使用中",
                    WearSlot.OffHand when Gear.At(P, WearSlot.Shield) != null => "盾を使用中",
                    _ => "─"
                };
                string details = item == null
                    ? "持ち物から装備する品を選ぼう。\n\n左手の武器と盾は同時に使えない。両手武器や弓は右手の欄から選べる。"
                    : ItemText(item, true);
                if (slot is WearSlot.MainHand or WearSlot.OffHand)
                {
                    bool main = P.Weapon is { Durability: > 0 };
                    bool unarmed = !main && Gear.At(P, WearSlot.OffHand) is not { Durability: > 0 };
                    if (item is { Durability: > 0 } || unarmed && (slot == WearSlot.MainHand || !Hands.Right(P)))
                    {
                        bool second = slot == WearSlot.OffHand && main;
                        int aim = Sim.AimScore(P, unarmed ? null : item, second);
                        string style = unarmed ? $"格闘 Lv {Talents.Level(P, Talent.格闘)}" :
                            second ? "二撃目" : Gear.Range(item) > 1 ? "射撃" : "近接";
                        details = $"{style}    命中達成値 {aim}    回避 {Sim.Evasion(P)}\n\n" + details;
                    }
                }
                int selected = entries.Count;
                entries.Add(new($"{label}    {item?.Label ?? empty}", details,
                    () => ChangeGear(slot, wearer, selected), item == null ? Dim : Hue(item)));
            }
            foreach (var slot in Enum.GetValues<WearSlot>())
                if (slot != WearSlot.Pet) SlotRow(P, slot);
            foreach (var pet in NearbyPets()) SlotRow(pet, WearSlot.Pet);
        }
        else if (tab == 1)
        {
            foreach (var def in ItemDefinitions.All.Values.Where(d => d.Kind == Kind.Weapon))
            {
                var skill = SkillDefinitions.Weapon(def.Id)!;
                int level = skill.Level(P);
                int rate = Guilds.PracticeBonus(g, P, def.Id) + 1;
                string progress = $"{skill.Progress(P)}\n{skill.Describe(P, rate)}\n[Shift+B] 戦士ギルド";
                bool equipped = Gear.Equipped(P).Any(i => i.BaseId == def.Id);
                entries.Add(new($"{Column(skill.Name, 12)}Lv {level,2}" + (equipped ? "    装備中" : "") + (rate > 1 ? $"    ×{rate}" : ""),
                    $"威力 +{Society.SkillDamage(level)}    命中 +{Society.SkillAccuracy(level)}%\n{progress}" +
                    "\n\n同種の武器は材質や銘が変わっても経験を引き継ぐ。空振りも練習になる。" +
                    "\n\n命中には器用と筋力が影響する。弓は筋力の代わりに知力を使う。二刀流の二撃目は命中 −10、防御を引く前の威力が約 2/3 になる。" +
                    "\n弓を装備し [Shift+O] で矢を選ぶと [O] で射撃できる。",
                    null, equipped ? Gold : Paper));
            }
        }
        else
        {
            foreach (string element in ElementData.Names)
            {
                int whole = Society.Resistance(P, -1, element);
                string details = $"全身    {whole:+0;-0;±0} 段階\n\n装備の合計（全身と局所）\n";
                for (int i = 0; i < P.Hp.Length; i++)
                    if (!AnatomyRules.Missing(P, i))
                        details += $"{Sim.BodyPart(P, i)}    {Society.Resistance(P, i, element):+0;-0;±0} 段階\n";
                entries.Add(new(element, details + "\n１段階で 5% 変化する。実際の耐性は体質や術の効果を加え、−20 ～ 20 段階に収まる。"));
            }
        }
        Open(pages[tab] + "    /    " + P.Name, entries, null, index,
            "[Tab] 装備 / 熟練度 / 耐性    [Enter] 変更", () => Equipment(Cycle(tab + TabStep, pages.Length)));
    }

    void ShootBow()
    {
        if (!Hands.Right(P) || !Hands.Left(P)) { g.Log("弓には両手が必要だ。義手を装着するか、欠損を再生しよう。"); return; }
        int range = Gear.Range(P.Weapon);
        if (range <= 1) { g.Log("[W] で弓を装備しよう。"); return; }
        if (Arrows.Ready(P) is not { } arrow) { Quiver(); return; }
        var targets = Visible(range).Where(a => Sim.ShotClear(g, a)).ToArray();
        if (targets.Length == 0) { g.Log("射線上に他の生物や壁があるか、標的が見えない。"); return; }
        void Select(Actor target)
        {
            void Fire() => Act(() => Sim.Shoot(g, target));
            CheckStrike(target, Fire, ShootBow);
        }
        Open($"弓の標的    /    射程 {range} 歩    {arrow.Name}", targets.Select(target =>
        {
            if (!CreatureLore.Certain(g, target))
                return new Row($"  ?%   {target.Name}    {target.Distance(P)}歩", Profile(target), () => Select(target), target.Hostile ? Coral : Paper);
            var contest = Sim.PhysicalContest(P, target, P.Weapon);
            string preview = $"命中率 {contest.Chance}%    命中 {contest.Aim} 対 回避 {contest.Dodge}＋1～100";
            return new Row($"{contest.Chance,3}%   {target.Name}    {target.Distance(P)}歩",
                preview + "\n\n" + Profile(target), () => Select(target), target.Hostile ? Coral : Paper);
        }));
    }
}
