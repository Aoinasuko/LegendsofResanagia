using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    // All mixed lists (worn gear and bag contents) reserve the same column as the pack.
    Row CarriedItem(Item item, Action? choose, string note = "", string prefix = "", int? color = null, int count = 1)
    {
        bool worn = !P.Bag.Contains(item);
        string where = worn ? Gear.SlotLabel(P, item) : "";
        return new(prefix + Symbol(item) + " " + item.Label + ItemSuffix(item) + (count > 1 ? $" ×{count}" : ""),
            ItemText(item, true, ArcLines(where, note)), choose, color ?? Hue(item),
            ItemOnly: true, Marker: worn ? "E" : "", SortItem: item, SortCount: count);
    }

    void AddEquipActions(List<Row> actions, Item item, int index)
    {
        string details = ItemText(item, true);
        if (!P.Bag.Contains(item))
        {
            actions.Add(new(Loc.T("UI.Equipment.AddEquipActions.01", Gear.SlotLabel(P, item)), details, () => Act(() => Society.Unequip(g, item)),
                Option: new(item, P, Gear.WornAt(P, item))));
            return;
        }
        void Option(string name, WearSlot slot)
        {
            if (Hands.Restriction(P, slot, item) != null)
            {
                actions.Add(new(name + Loc.T("UI.Equipment.Option.01"), details, null, Dim, Option: new(item, P, slot)));
                return;
            }
            string previous = Gear.At(P, slot) is { } old ? Loc.T("UI.Equipment.Option.02") + old.Label : "";
            actions.Add(new(name, OnOverview(details, previous), () => TryItem(item, () => Society.Equip(g, item, slot)), Hue(item), Option: new(item, P, slot)));
        }
        switch (Gear.Slot(item))
        {
            case WearSlot.MainHand when !Gear.TwoHands(item):
                Option(Loc.T("UI.Equipment.AddEquipActions.02"), WearSlot.MainHand);
                Option(Loc.T("UI.Equipment.AddEquipActions.03"), WearSlot.OffHand);
                break;
            case WearSlot.Ring:
                Option(Loc.T("UI.Equipment.AddEquipActions.04"), WearSlot.Ring);
                Option(Loc.T("UI.Equipment.AddEquipActions.05"), WearSlot.LeftRing);
                break;
            case WearSlot.Pet:
                actions.Add(new(Loc.T("UI.Equipment.AddEquipActions.06"), details, () =>
                    PetArmorTarget(item, index)));
                break;
            default:
                Option(Loc.T("UI.Equipment.AddEquipActions.11") + Gear.SlotLabel(P, item), Gear.Slot(item));
                break;
        }
    }

    void PetArmorTarget(Item item, int index)
    {
        string label = Loc.T("UI.Equipment.AddEquipActions.08");
        void Again() => PetArmorTarget(item, index);
        ChooseSquare(label, (x, y) => ResolveSquare(label,
            NearbyPets().Where(pet => pet.X == x && pet.Y == y).Select(pet =>
                new Row(pet.Name, Profile(pet) + Loc.T("UI.Equipment.AddEquipActions.09") +
                    (Gear.At(pet, WearSlot.Pet)?.Label ?? Loc.T("UI.Equipment.AddEquipActions.10")),
                    () => TryItem(item, () => Society.Equip(g, item, WearSlot.Pet, pet)), Option: new(item, pet, WearSlot.Pet))),
            Again), () => ItemMenu(item, index));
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
            choices.Add(new(Loc.T("UI.Equipment.ChangeGear.01") + Symbol(current) + " " + current.Label, ItemText(current, true),
                () => Act(() => Society.Unequip(g, current, pet)), Hue(current), ItemOnly: true, Marker: "E", SortItem: current,
                Option: new(current, wearer, slot)));
        foreach (var item in P.Bag.Where(i => FitsSlot(i, slot)))
        {
            if (Hands.Restriction(wearer, slot, item) != null)
                choices.Add(CarriedItem(item, null, color: Dim) with { Name = Symbol(item) + " " + item.Label + Loc.T("UI.Equipment.ChangeGear.02"), Option = new(item, wearer, slot) });
            else choices.Add(CarriedItem(item, () => TryItem(item, () => Society.Equip(g, item, slot, pet))) with { Option = new(item, wearer, slot) });
        }
        if (choices.Count == 0) choices.Add(new(Loc.T("UI.Equipment.ChangeGear.03"), ""));
        Open(Loc.T("UI.Equipment.ChangeGear.05", wearer.Name, Gear.Label(slot)), choices, () => Equipment(index: index));
    }

    void Equipment(int tab = 0, int index = 0)
    {
        var pages = new[] { Loc.T("UI.Equipment.Equipment.01"), Loc.T("UI.Equipment.Equipment.02"), Loc.T("UI.Equipment.Equipment.03") };
        var entries = new List<Row>();
        if (tab == 0)
        {
            void SlotRow(Actor wearer, WearSlot slot)
            {
                var item = Gear.At(wearer, slot);
                string label = wearer == P ? Gear.Label(slot) : Loc.T("UI.Equipment.SlotRow.01") + wearer.Name;
                if (item == null && Hands.Restriction(wearer, slot) is { } reason)
                {
                    entries.Add(new(Loc.T("UI.Equipment.SlotRow.02", label), reason, null, Dim, Marker: "", Section: pages[tab]));
                    return;
                }
                string empty = slot switch
                {
                    WearSlot.OffHand or WearSlot.Shield when Gear.TwoHands(P.Weapon) => Loc.T("UI.Equipment.SlotRow.03"),
                    WearSlot.Shield when Gear.At(P, WearSlot.OffHand) != null => Loc.T("UI.Equipment.SlotRow.04"),
                    WearSlot.OffHand when Gear.At(P, WearSlot.Shield) != null => Loc.T("UI.Equipment.SlotRow.05"),
                    _ => "─"
                };
                string details = item == null ? "" : ItemText(item, true);
                if (slot is WearSlot.MainHand or WearSlot.OffHand)
                {
                    bool main = P.Weapon is { Durability: > 0 };
                    bool unarmed = !main && Gear.At(P, WearSlot.OffHand) is not { Durability: > 0 };
                    if (item is { Durability: > 0 } || unarmed && (slot == WearSlot.MainHand || !Hands.Right(P)))
                    {
                        bool second = slot == WearSlot.OffHand && main;
                        int aim = Sim.AimScore(P, unarmed ? null : item, second);
                        string style = unarmed ? Loc.T("UI.Equipment.SlotRow.07", Talents.Level(P, Talent.格闘)) :
                            second ? Loc.T("UI.Equipment.SlotRow.08") : Gear.Range(item) > 1 ? Loc.T("UI.Equipment.SlotRow.09") : Loc.T("UI.Equipment.SlotRow.10");
                        details = OnOverview(details, Loc.T("UI.Equipment.SlotRow.11", style, aim, Sim.Evasion(P)));
                        if (unarmed) details += "\n" + Loc.T("Battle.Natural") + "\n" + MethodDetails(AttackMethods.Available(P, null), P);
                    }
                }
                int selected = entries.Count;
                string name = item == null ? empty : Symbol(item) + " " + item.Label;
                entries.Add(new($"{label}    {name}", details,
                    () => ChangeGear(slot, wearer, selected), item == null ? Dim : Hue(item),
                    ItemOnly: item != null, Marker: item == null ? "" : "E", Section: pages[tab],
                    Option: item == null ? null : new(item, wearer, slot)));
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
                string progress = Loc.T("UI.Equipment.Equipment.04", skill.Progress(P), skill.Describe(P, rate));
                bool equipped = Gear.Equipped(P).Any(i => i.BaseId == def.Id);
                entries.Add(new($"{Column(Loc.Label(skill.Name), 12)}Lv {level,2}" + (rate > 1 ? $"    ×{rate}" : ""),
                    Loc.T("UI.Equipment.Equipment.06", Society.SkillDamage(level), Society.SkillAccuracy(level), progress),
                    null, equipped ? Gold : Paper, Marker: equipped ? "E" : "", Section: pages[tab]));
            }
        }
        else
        {
            foreach (string element in ElementData.Names)
            {
                int whole = Society.Resistance(P, -1, element);
                string details = Loc.T("UI.Equipment.Equipment.10", whole);
                for (int i = 0; i < P.Hp.Length; i++)
                    if (!AnatomyRules.Missing(P, i))
                        details += Loc.T("UI.Equipment.Equipment.11", Loc.Label(Sim.BodyPart(P, i)), Society.Resistance(P, i, element));
                entries.Add(new(ResistanceLabel(element), details, Section: pages[tab]));
            }
        }
        Open(pages[tab] + "    /    " + P.Name, entries, null, index,
            Loc.T("UI.Equipment.Equipment.13"), () => Equipment(Cycle(tab + TabStep, pages.Length)));
    }

    void ShootBow()
    {
        if (!Hands.Right(P) || !Hands.Left(P)) { g.Log(Loc.T("Log.Equipment.ShootBow.01")); return; }
        int range = Gear.Range(P.Weapon);
        if (range <= 1) { g.Log(Loc.T("Log.Equipment.ShootBow.02")); return; }
        if (Arrows.Ready(P) is not { } arrow) { Quiver(); return; }
        if (g.LockedTarget is { } chosen)
        {
            if (!Sim.ShotClear(g, chosen)) { g.Log(Loc.T("Target.BowBlocked")); return; }
            CheckStrike(chosen, () => Act(() => Sim.Shoot(g, chosen)), CloseMenu);
            return;
        }
        var targets = Visible(range).Where(a => Sim.ShotClear(g, a)).ToArray();
        if (targets.Length == 0) { g.Log(Loc.T("Log.Equipment.ShootBow.03")); return; }
        void Select(Actor target)
        {
            void Fire() => Act(() => Sim.Shoot(g, target));
            CheckStrike(target, Fire, ShootBow);
        }
        Open(Loc.T("UI.Equipment.ShootBow.01", range, arrow.Label), targets.Select(target =>
        {
            if (Illusion(target) is { } image)
                return new Row(Loc.T("UI.Equipment.ShootBow.02", image.Name, target.Distance(P)), image.Hint, () => Select(target), image.Color);
            if (!CreatureLore.Certain(g, target))
                return new Row(Loc.T("UI.Equipment.ShootBow.02", target.DisplayName(g), target.Distance(P)), Profile(target), () => Select(target), target.Hostile ? Coral : Paper);
            var contest = Sim.PhysicalContest(P, target, P.Weapon);
            string preview = Loc.T("UI.Equipment.ShootBow.03", contest.Chance, contest.Aim, contest.Dodge);
            return new Row(Loc.T("UI.Equipment.ShootBow.04", contest.Chance, target.DisplayName(g), target.Distance(P)),
                preview + "\n\n" + Profile(target), () => Select(target), target.Hostile ? Coral : Paper);
        }));
    }
}
