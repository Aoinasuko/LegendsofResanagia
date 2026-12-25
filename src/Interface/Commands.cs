using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    IEnumerable<Actor> Visible(int distance = 20) => g.Actors.Where(a => a.Alive && a.Distance(P) <= distance &&
        Sim.CanSee(g, a)).OrderBy(a => a.Distance(P)).ThenByDescending(a => a.Hostile);
    static bool InspectKey(Keys key) => key is Keys.OemSemicolon or Keys.Oemplus or Keys.X;
    static bool LogKey(Keys key) => key is Keys.OemQuestion or Keys.Divide or Keys.L;

    void PlayKey(Keys k, bool shift)
    {
        var (dx, dy) = Direction(k);
        if (dx != 0 || dy != 0)
        {
            if (shift) { StartRun(dx, dy); return; }
            var a = g.Occupant(P.X + dx, P.Y + dy, P.Z);
            if (a is { Hostile: false, Companion: false } && !Perception.Hidden(g, a)) { Meet(a); return; }
            if (a is { Hostile: true } && !Perception.Hidden(g, a) && Gear.Range(P.Weapon) > 1 &&
                g.At(a.X, a.Y, P.Z) is { Walkable: true, Open: false } destination &&
                (P.Z == 0 || Sim.WaterPassage(Here, destination))) { Attack(a, false); return; }
            void Move() => Act(() => Sim.Move(g, dx, dy));
            if (a == null && g.At(P.X + dx, P.Y + dy, P.Z).Trap is { Found: true } trap)
                Confirm(Loc.T("UI.Commands.PlayKey.01"), TrapInfo(trap) + Loc.T("UI.Commands.PlayKey.02"), Move);
            else Move();
            return;
        }
        var command = k | (shift ? Keys.Shift : Keys.None);
        if (InspectKey(command)) command = Keys.X;
        if (LogKey(command)) command = Keys.L;
        if (command != Keys.None && ActionDefinitions.All.Find(a => a.Key == command) is { } action)
        {
            RunAction(action);
            return;
        }
        ExecuteField(command);
    }

    void ExecuteField(Keys command)
    {
        switch (command)
        {
            case Keys.PageUp: case Keys.Shift | Keys.Oemcomma: Act(() => Sim.Climb(g, 1)); break;
            case Keys.PageDown: case Keys.Shift | Keys.OemPeriod: Act(() => Sim.Climb(g, -1)); break;
            case Keys.Decimal: case Keys.OemPeriod: Act(() => { Sim.Tick(g); return true; }, false); break;
            case Keys.NumPad5: case Keys.Space: Act(() => true); break;
            case Keys.I: Pack(); break;
            case Keys.A: UseItems(); break;
            case Keys.Oemcomma: case Keys.G: GroundItems(); break;
            case Keys.Shift | Keys.J: ErrandMenu(); break;
            case Keys.D1: MiningMenu(); break;
            case Keys.D2: ConstructionMenu(); break;
            case Keys.H: Health(); break;
            case Keys.S: Act(() => Traps.Search(g)); break;
            case Keys.C: case Keys.Shift | Keys.C: DisarmMenu(); break;
            case Keys.W: Equipment(); break;
            case Keys.Shift | Keys.T: TargetMenu(); break;
            case Keys.Shift | Keys.G: FishingMenu(); break;
            case Keys.O: ShootBow(); break;
            case Keys.Shift | Keys.O: Quiver(); break;
            case Keys.Shift | Keys.F: CraftMenu(); break;
            case Keys.Shift | Keys.S: SaveAtExit(); break;
            case Keys.Y: Act(() => Sim.ToggleBoat(g)); break;
            case Keys.F: Act(() => Sim.Forage(g)); break;
            case Keys.K: Spells(); break;
            case Keys.R: RestOptions(false); break;
            case Keys.Enter: ActionMenu(false); break;
            case Keys.Tab: ActionMenu(true); break;
            case Keys.T: Interact(); break;
            case Keys.V: Guide(); break;
            case Keys.Shift | Keys.B: Civic(); break;
            case Keys.B: StartBuild(); break;
            case Keys.D: StartDig(); break;
            case Keys.M: Atlas(P.X, P.Y); break;
            case Keys.U: if (P.Z != 0) TowardSurface(); else if (g.MarkX >= 0) Travel(g.MarkX, g.MarkY); else g.Log(Loc.T("Log.Commands.ExecuteField.01")); break;
            case Keys.Shift | Keys.H: History(); break;
            case Keys.J: Journal(); break;
            case Keys.P: Party(); break;
            case Keys.N: Abilities(); break;
            case Keys.L: OpenLog(); break;
            case Keys.X: StartInspect(P.X, P.Y); break;
            case Keys.Escape: Pause(); break;
        }
    }
    void Act(Func<bool> command, bool tick = true, int cost = 1)
    {
        bool wasWon = g.Won;

        CloseMenu();
        int speed = Sim.Speed(P);
        if (P.Sleep > 0) route.Clear();
        else if (Sim.Immobilized(P))
        {
            route.Clear();
            g.Log(P.Unconscious ? Sim.VitalStatus(P) + Loc.T("Log.Commands.Act.01") : Loc.T("Log.Commands.Act.02"));
            Sim.Tick(g);
        }
        else if (command())
        {
            BaseKnowledge.Observe(g);
            Markets.Moved(g);
            Detention.Follow(g);
            if (tick)
                for (int i = 0; i < cost && P.Alive && g.Won == wasWon; i++)
                {
                    Sim.SpendAction(g, speed);
                    if (P.Sleep > 0 || Sim.Immobilized(P)) break;
                }
            Scenarios.Evaluate(g);
        }
        if (P.Sleep > 0 && P.Alive)
        {
            route.Clear();
            Sim.SleepUntilRested(g);
            Scenarios.Evaluate(g);
        }
        Society.UpdateRumors(g);
        if (!P.Alive || g.Won != wasWon)
        {
            route.Clear(); page = !P.Alive ? Page.Dead : Page.End;
            SaveAtExit();
        }
    }
    static string ItemText(Item i, bool carried = false)
    {
        string origin = i.Origin.Length > 0 && (carried || i.Identified)
            ? Loc.T("UI.Commands.ItemText.01", Society.HistoryDate(i.Year), i.Origin) : "";
        string mass = (i.Trap is { Found: true } trap ? TrapInfo(trap) + "\n\n" : "") +
            Markets.Tag(i) + Inventory.Kg(Inventory.Mass(i));
        if (i.Kind == Kind.Book && i.Effect != "白紙") mass += Loc.T("UI.Commands.ItemText.02", i.ReadsLeft, i.MaxReads);
        if (!i.Identified)
        {
            string appearance = i.Appearance.Length > 0 && i.Appearance != i.Name && i.Appearance != i.Label
                ? Loc.T("UI.Commands.ItemText.03") + i.Appearance : "";
            return mass + appearance + "\n" + Society.Describe(i) + origin;
        }
        string text = Loc.T("UI.Commands.ItemText.04", Rarities[(int)i.Rarity], i.Level);
        if (i.Kind is Kind.Weapon or Kind.Armor && MaterialDefinitions.Of(i) is { } m &&
            ItemDefinitions.All.TryGetValue(i.BaseId, out var def))
        {
            string alternate = def.FullName(m, i.Rarity == Rarity.Unique || i.Name.EndsWith(m.Kana + def.Kana, StringComparison.Ordinal) ? 0 : 2);
            text += Loc.T("UI.Commands.ItemText.05", alternate, i.Effect, i.MaterialBonus);
        }
        else if (i.Material.Length > 0) text += Loc.T("UI.Commands.ItemText.06", Loc.Label(i.Material));
        text += "    " + mass + "\n\n" + Society.Describe(i);
        if (Enhancement.Details(i) is { Length: > 0 } protection) text += "\n" + protection;
        if (i.Rarity != Rarity.Unique && ItemDefinitions.Behavior(i) is Item_Expedition { Wear: > 0 } tool)
            text += "\n" + Loc.T("Daily.Uses", (i.Durability + tool.Wear - 1) / tool.Wear + (i.Durability > 0 ? i.Enhancement : 0));
        if (i.Kind is Kind.Weapon or Kind.Armor) text += "\n" + Gear.Details(i);
        if (i.Recipe.Length > 0 && i.Effect is not ("水" or "毒液" or "白紙"))
        {
            string year = i.Origin.Length == 0 ? Loc.T("UI.Commands.ItemText.07", i.Year) : "";
            text += Loc.T("UI.Commands.ItemText.08", year, i.Appearance, i.Recipe);
        }
        return text + origin;
    }
    void Pack(int index = 0)
    {
        var gear = Gear.Equipped(P).Select(i => (Item: i, Count: 1));
        var entries = gear.Concat(Inventory.Stacks(P.Bag)).Select((entry, j) =>
        {
            var item = entry.Item;
            string prefix = P.Bag.Contains(item) ? "   " : Loc.T("UI.Commands.Pack.01");
            string label = prefix + Symbol(item) + "  " + item.Label + (entry.Count > 1 ? $"  ×{entry.Count}" : "");
            if (Journals.IsPage(item)) label += "    " + Journals.Count(item);
            if (item.Kind == Kind.Book && item.Effect != "白紙") label += Loc.T("UI.Commands.Pack.02", item.ReadsLeft, item.MaxReads);
            string details = ReadingNotes(item) + ItemText(item, true) + Nutrition.Preview(P, item) + ScrollPreview(item);
            if (item.Kind == Kind.Arrow && P.QuiverId == item.Id) details = Loc.T("UI.Commands.Pack.03") + details;
            if (entry.Count > 1) details += Loc.T("UI.Commands.Pack.04", Inventory.Kg(entry.Count * item.Weight));
            if (!P.Bag.Contains(item)) details = Gear.SlotLabel(P, item) + "\n" + details;
            return new Row(label, details, () => ItemMenu(item, j), Hue(item));
        });
        Open(Loc.T("UI.Commands.Pack.05", Society.StackCount(P), Inventory.Kg(Society.LoadGrams(P)), Sim.Speed(P), P.Gold, Inventory.Limit, Inventory.Kg(Sim.FreeLoad)),
            entries, null, index, Loc.T("UI.Commands.Pack.06"));
    }
    void ItemMenu(Item i, int index)
    {
        bool useOnly = index == FromUseList;
        if (useOnly && (!P.Bag.Contains(i) || !UsableItem(i, true))) { UseItems(); return; }
        if (Markets.Unpaid(i)) { ReturnMerchandise(i, index); return; }
        var actions = new List<Row>();
        string details = ReadingNotes(i) + ItemText(i, true) + Nutrition.Preview(P, i) + ScrollPreview(i);
        void Use()
        {
            if (i.Kind == Kind.Scroll && i.Formula is { Spell: true } scroll && i.WonderId.Length == 0 && i.Effect == scroll.Name)
            {
                AimSpell(scroll, i, () => ItemMenu(i, index));
                return;
            }
            void Perform() => Act(() => Society.Use(g, i));
            void Cancel() => ItemMenu(i, index);
            void Prepare()
            {
                if (i.WonderId.Length > 0 ? Wonders.NeedsHealing(i) :
                    i.Kind is Kind.Potion or Kind.Scroll && (i.Effect is "治癒" or "解毒" ||
                        i.Formula is { Spell: false } f && f.Effects.Any(e => e.When != Trigger.滞在 && e.Effect == Essence.Heal)))
                    Healing(Perform, Cancel);
                else Perform();
            }
            CheckItemRisk(i, Prepare, Cancel);
        }
        if (i.Kind is Kind.Weapon or Kind.Armor) AddEquipActions(actions, i, index);
        else if (Wonders.IsUrn(i))
            actions.Add(new(Loc.T(i.NameKnown ? "Artifact.Choose" : "UI.Commands.ItemMenu.01"), details,
                () => ConfirmUnidentified(i, () => AlchemyUrn(i, index), ResumeItemMenu()), i.NameKnown ? Gold : Paper));
        else if (Wonders.IsArtifact(i) && i.Kind != Kind.Wand)
        {
            string verb = i.Identified && Wonders.EternalLamp(i)
                ? Loc.T(i.WonderPaused ? "Eternal.LightAction" : "Eternal.DouseAction")
                : Loc.T("UI.Commands.ItemMenu.01");
            actions.Add(new(verb, details, () => TryItem(i, () => Society.Use(g, i))));
        }
        else if (Journals.IsPage(i))
            actions.Add(new(Loc.T("Page.Open"), details, () => JournalMenu(i, () => ItemMenu(i, index)), Aqua));
        else if (i.Identified && i.Rarity != Rarity.Unique && ItemDefinitions.Behavior(i) is Item_Expedition { IsRope: true })
            RopeActions(i, actions, details);
        else if (ItemDefinitions.Behavior(i) is Item_Usable)
            actions.Add(new(UseVerb(i.Kind) ?? Loc.T("UI.Commands.ItemMenu.01"), details, () => TryItem(i, () => Society.Use(g, i))));
        else if (i.Kind == Kind.Container)
        {
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.02"), details, () => OpenContainer(i, () => ItemMenu(i, index))));
            if (Sharing.Owned(g, i)) actions.Add(SharingRow(i.Shared, () => Sharing.Toggle(g, i)));
        }
        else if (!i.Identified)
        {
            // Target pickers and healing previews would reveal the effect.
            // Let the simulation choose the target just as for automatic use.
            if (UseVerb(i.Kind) is { } verb)
                actions.Add(new(verb, details, () => TryItem(i, () => Society.Use(g, i))));
        }
        else if (i.Kind == Kind.Wand) WandActions(i, index, details, actions);
        else if (i.Kind == Kind.Potion && i.Formula is { Spell: false } coating && Effect_Enhance.Targeted(coating))
            actions.Add(new(Loc.T("Infusion.Coat"), details, () => Infuse(coating, i, () => ItemMenu(i, index)), Aqua));
        else if (i.Kind == Kind.Scroll && i.Effect == Wands.ChargeSpell && i.WonderId.Length == 0)
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.03"), UseNotes(i) + details, () => ChargeMenu(() => ItemMenu(i, index), scroll: i), Aqua));
        else if (i.Kind == Kind.Seed)
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.04"), details, () => ItemSubmenu(() => PlantSeedMenu(i)), Moss));
        else if (i.Kind == Kind.Arrow) AddArrowOptions(i, actions);
        else if (Smithing.IsBench(i))
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.05"), details + Loc.T("UI.Commands.ItemMenu.06"), () => Act(() => Society.Drop(g, i)), Gold));
        else if (i.Kind == Kind.Resource)
        {
            if (Discipline.Contents(g, i) is { } liquid)
                actions.Add(new(Loc.T("UI.Commands.ItemMenu.07"), details + "\n\n" + Flora.Amount(liquid.Effect, liquid.Power),
                    () => Act(() => Discipline.Drink(g, i)), Aqua));
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.08"), details, () => ItemSubmenu(CraftMenu), Gold));
        }
        else if (Fishing.IsTackle(i))
            actions.Add(new(Loc.T("Action.Angle"), details, () => ItemSubmenu(() => FishingMenu(i)), Aqua));
        else if (Mining.IsTool(i)) actions.Add(new(Loc.T("UI.Commands.ItemMenu.09"), details, StartDig, Gold));
        else if (Restoration.IsProsthesis(i)) ProsthesisActions(i, actions, details);
        else if (Cooking.Knife(i))
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.10"), details, Cooking.ReadyKnife(i) ?
                () => KnifeMenu(i, ResumeItemMenu()) : null, Cooking.ReadyKnife(i) ? Coral : Dim));
        else if (i.Kind == Kind.Corpse) ButcherAction(i, actions);
        else if (i.Kind is Kind.Tool or Kind.Ingredient)
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.11"), details, () => ItemSubmenu(CookingMenu), Gold));
        else if (i.Kind == Kind.Sign) SignActions(i, actions);
        else if (i.Kind == Kind.Cage) actions.Add(new(Loc.T("UI.Commands.ItemMenu.05"), Loc.T("UI.Commands.ItemMenu.12"), () => Act(() => Society.Drop(g, i)), Gold));
        else if (i.Kind is not (Kind.Blood or Kind.Material or Kind.Gold) && !Arrows.Oil(i.Effect) && i.Effect != "白紙")
            actions.Add(new(UseVerb(i.Kind) ?? Loc.T("UI.Commands.ItemMenu.01"), UseNotes(i) + details, Use, Hue(i)));
        if (i.Identified && i.Kind == Kind.Potion && i.Formula is { Spell: false } fluid && !Effect_Enhance.Targeted(fluid))
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.13"), Loc.T("UI.Commands.ItemMenu.14") + details, () => AimPotion(i, index), Aqua));
        if (CanApplyToArrow(i)) actions.Add(new(Loc.T("UI.Commands.ItemMenu.15"), CoatingNotes(i) + Loc.T("UI.Commands.ItemMenu.16"), () => PickShaft(i), Gold));
        else if (i.Identified && Arrows.Oil(i.Effect))
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.15"), Loc.T("UI.Commands.ItemMenu.17") + details, null, Dim));
        if (useOnly)
        {
            Open(i.Label, actions, () => UseItems(i));
            return;
        }
        if (!i.Identified)
        {
            if (KnowsSpell("鑑定"))
            {
                int cost = Talents.Cost(P, "鑑定");
                int loss = Mana.VitalCost(P, cost);
                bool ready = CanCast("鑑定");
                string warning = loss > 0 && ready ? CastWarning(cost) + "\n\n" : "";
                actions.Add(new(Loc.T("UI.Commands.ItemMenu.18", StockLabel("鑑定"), CastPrice(cost)), StockNotes("鑑定") + warning + details,
                    !ready ? null : () => ConfirmCastCost("鑑定", () => Act(() => Society.Identify(g, i, true)), ResumeItemMenu()),
                    !ready ? Dim : loss == 0 ? Paper : Coral));
            }
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.19"), details, () => Act(() => Society.Identify(g, i, false))));
        }
        if (i.Identified && !Wonders.InfiniteWand(i) && i.Formula is { } research)
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.20"), ResearchNotes(research), () => ResearchLine(research, () => ItemMenu(i, index)), Aqua));
        if (i.Identified && i.Rarity == Rarity.Unique)
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.21"), Loc.T("UI.Commands.ItemMenu.22") + details,
                () => RegisterItem(i), Aqua));
        if (i.Kind == Kind.Gold)
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.23"), details,
                () => GoldAmount("Gold.Drop", i, n => Society.Drop(g, i, n), () => ItemMenu(i, index)), Gold));
        else if (P.Bag.Contains(i) && i.Kind != Kind.Blood)
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.23"), details, () => Act(() => Society.Drop(g, i)), Dim));
        if (i.Origin.Length > 0)
            actions.Add(new(Loc.T("UI.Commands.ItemMenu.24"), details,
                () => History(itemId: i.Id, cancel: () => ItemMenu(i, index)), Gold));
        Open(i.Label, actions, () => Pack(index));
    }
    void Shop(Actor a, bool selling = false)
    {
        string tribute = a.CaravanId != 0 ? "" : g.Site(a.SiteId)?.Tribute ?? "";
        var funds = tribute.Length == 0 ? $"{P.Gold} G" : Loc.T("UI.Commands.Shop.01", tribute, P.Bag.Count(i => i.Name == tribute));
        Open($"{a.DisplayName(g)}    /    {(selling ? Loc.T("UI.Commands.Shop.02") : tribute == "" ? Loc.T("UI.Commands.Shop.03") : Loc.T("UI.Commands.Shop.04"))}    /    {funds}", (selling ? P.Bag : a.Bag).Where(i => i.Kind != Kind.Gold).Select(i =>
            new Row(i.Label + "    " + (selling ? SaleLabel(a, i) : Society.Cost(g, a, i)), ReadingNotes(i) + ItemText(i),
                () => Act(() => selling ? Society.Sell(g, a, i) : Society.Buy(g, a, i)), Hue(i))), () => Meet(a), 0,
            tribute == "" ? Loc.T("UI.Commands.Shop.05") : Loc.T("UI.Commands.Shop.06"), tribute == "" ? () => Shop(a, !selling) : null);
    }
    IEnumerable<Item> Appraisable() => P.Bag.Concat(Gear.Equipped(P)).Where(i => !i.Identified && !Markets.Unpaid(i));

    void Identify(bool magic, Action cancel)
    {
        Open(magic ? Loc.T("UI.Commands.Identify.01", CastPrice(Talents.Cost(P, "鑑定"))) : Loc.T("UI.Commands.Identify.02"), Appraisable().Select(i =>
            new Row((P.Bag.Contains(i) ? "" : Loc.T("UI.Commands.Identify.03")) + i.Label, ItemText(i), () => Act(() => Society.Identify(g, i, magic)))), cancel);
    }
    void Spells() => Spells(0);
    void Spells(int selected)
    {
        if (P.Skills.Count == 0) { g.Log(Loc.T("Log.Commands.Spells.01")); return; }
        Open(Loc.T("UI.Commands.Spells.01", P.Mp, Sim.VitalStatus(P)), P.Skills.Select((s, index) =>
        {
            int cost = Talents.Cost(P, s);
            int burden = Mana.VitalCost(P, cost);
            bool available = CanCast(s);
            string label = $"{SpellKnowledge.Label(P, s)}   {StockLabel(s)}   {CastPrice(cost)}    Lv {Talents.SpellLevel(P, s)}";
            string detail = SpellSummary(s);
            if (!SpellKnowledge.Unknown(P, s)) detail += "\n\n" + (s switch
            {
                "鑑定" => Loc.T("UI.Commands.Spells.02"),
                "治癒" => Loc.T("UI.Commands.Spells.03"),
                "守護" => Loc.T("UI.Commands.Spells.04"),
                "灯明" => Loc.T("UI.Commands.Spells.05"),
                "火矢" => Loc.T("UI.Commands.Spells.06"),
                _ => Spellcraft.Details(s)
            });
            if (burden > 0 && P.Silenced <= 0 && SpellStock.Remaining(P, s) != 0)
                detail = CastWarning(cost) + "\n\n" + detail;
            detail = StockNotes(s) + detail;
            void Select() => ConfirmCastCost(s, () => ChooseSpell(s, index), () => Spells(index));
            return new Row(label, detail, available ? Select : null, !available ? Dim : burden > 0 ? Coral : Sky);
        }), null, selected);
    }

    string CastPrice(int cost)
    {
        if (P.Silenced > 0) return Loc.T("UI.Commands.CastPrice.01");
        if (!Mana.CanPay(g, P, cost)) return Loc.T("UI.Commands.CastPrice.02", cost);
        int loss = Mana.VitalCost(P, cost);
        return $"{cost} MP" + (loss > 0 ? Loc.T("UI.Commands.CastPrice.03", loss) : "");
    }

    string CastWarning(int cost)
    {
        if (P.Silenced > 0) return Loc.T("UI.Commands.CastWarning.01", P.Silenced);
        if (!Mana.CanPay(g, P, cost)) return Loc.T("UI.Commands.CastWarning.02");
        int loss = Mana.VitalCost(P, cost);
        return Loc.T("UI.Commands.CastWarning.03", cost - P.Mp, loss) +
            (loss >= P.VitalHp ? Loc.T("UI.Commands.CastWarning.04") : "");
    }

    void ConfirmCastCost(string spell, Action cast, Action cancel)
    {
        if (!SpellStock.Check(g, P, spell)) { cancel(); return; }
        int cost = Talents.Cost(P, spell);
        if (!Mana.CanPay(g, P, cost)) { g.Log(CastWarning(cost)); cancel(); return; }
        if (Mana.VitalCost(P, cost) == 0) { cast(); return; }
        string info = $"{SpellKnowledge.Label(P, spell)}    {CastPrice(cost)}\n{Sim.VitalStatus(P)}\n\n{CastWarning(cost)}";
        if (SpellKnowledge.Unknown(P, spell)) info += Loc.T("UI.Commands.ConfirmCastCost.01");
        Confirm(Loc.T("UI.Commands.ConfirmCastCost.02"), info + Loc.T("UI.Commands.ConfirmCastCost.03"), cast, cancel);
    }

    void ChooseSpell(string s, int index)
    {
        void Back() => Spells(index);
        void Invoke() => Act(() => Society.Cast(g, s));
        bool unknown = SpellKnowledge.Unknown(P, s);
        string label = SpellKnowledge.Label(P, s);
        if (Discipline.Spell(g, s) is { } formula) AimSpell(formula, null, Back);
        else if (s == "火矢" || Spellcraft.Attack(s))
        {
            const int range = 8;
            void CastAt(Actor a)
            {
                if (s == "火矢") Attack(a, true, Back);
                else CheckStrike(a, () => Act(() => Spellcraft.Cast(g, a, s)), Back, s, unknown);
            }
            if (g.LockedTarget is { } chosen)
            {
                if (chosen.Distance(P) > range) { CloseMenu(); g.Log(Loc.T("Target.SpellRange", range)); }
                else if (unknown && Mana.VitalCost(P, Talents.Cost(P, s)) == 0)
                    Confirm(label + Loc.T("UI.Commands.ChooseSpell.09"), chosen.DisplayName(g) + "\n" +
                        Loc.T("UI.Commands.ChooseSpell.10", CastPrice(Talents.Cost(P, s))), () => CastAt(chosen), Back);
                else CastAt(chosen);
                return;
            }
            Open(label + (unknown ? Loc.T("UI.Commands.ChooseSpell.01") : Loc.T("UI.Commands.ChooseSpell.02")), Visible(range).Select(a =>
                new Row(a.DisplayName(g), Loc.T("UI.Commands.ChooseSpell.03", range, CastPrice(Talents.Cost(P, s))) + Profile(a),
                    () => CastAt(a), a.Hostile ? Coral : Paper)), Back);
        }
        else if (unknown && s is ("鑑定" or Wands.ChargeSpell))
        {
            var items = s == "鑑定" ? Appraisable() : P.Bag.Where(Wands.NeedsCharge);
            Open(label + Loc.T("UI.Commands.ChooseSpell.04"), items.Select(i =>
                new Row((P.Bag.Contains(i) ? "" : Loc.T("UI.Commands.ChooseSpell.05")) + i.Label, CastPrice(Talents.Cost(P, s)) +
                    Loc.T("UI.Commands.ChooseSpell.06"),
                    () => Act(() => s == "鑑定" ? Society.Identify(g, i, true) : Wands.Recharge(g, P, i))))
                .DefaultIfEmpty(new Row(Loc.T("UI.Commands.ChooseSpell.07"), Loc.T("UI.Commands.ChooseSpell.08"), Back, Dim)), Back);
        }
        else if (unknown && Mana.VitalCost(P, Talents.Cost(P, s)) == 0)
            Confirm(label + Loc.T("UI.Commands.ChooseSpell.09"), Loc.T("UI.Commands.ChooseSpell.10", CastPrice(Talents.Cost(P, s))), Invoke, Back);
        else if (unknown) Invoke();
        else if (s == "鑑定") Identify(true, Back);
        else if (s == Wands.ChargeSpell) ChargeMenu(Back);
        else if (s == "治癒") Healing(Invoke, Back);
        else Invoke();
    }
    void Rest(bool inn = false)
    {
        if (Here.Aquatic) { g.Log(Loc.T("Log.Commands.Rest.01")); return; }
        int gain = Sim.RestGain(g, P, inn);
        string details = "\n\n" + Loc.T("UI.Commands.Rest.04") +
            (inn || Sim.RestingPlace(g, P) ? "\n\n" + Loc.T("Rest.Bedding") : "") +
            (inn ? Loc.T("UI.Commands.Rest.06") : Loc.T("UI.Commands.Rest.07"));
        string Preview(int hours)
        {
            if (P.Tireless) return Loc.T("Rest.Tireless");
            int after = Actor.RestPercentage(P.Rest + hours * 12 * gain);
            return Loc.T("Rest.Preview", P.RestPercent, after);
        }
        Open(inn ? Loc.T("UI.Commands.Rest.01") : Loc.T("UI.Commands.Rest.02"), new[] { 1, 3, 6, 8, 12 }.Select(hours =>
            new Row(hours + Loc.T("UI.Commands.Rest.03"), Preview(hours) + details, () => Act(() =>
                {
                    if (inn) { if (P.Gold < 5) { g.Log(Loc.T("Log.Commands.Rest.02")); return false; } P.Gold -= 5; P.Hunger = 100; }
                    Sim.Sleep(g, hours, inn); return true;
                }, false))));
    }
    string Profile(Actor a)
    {
        if (a != P) return CreatureProfile(a);
        return $"{a.Glyph}   {Loc.Label(a.Species)}   Lv {a.Level}   {JobName(a)}   {(a.Age != "" ? a.Age + Loc.T("UI.Commands.Profile.01") : "")}\n" +
            Sim.VitalStatus(a) + "\n" + FailureWarning(a) + $"{a.Description}\n{a.Background}\n\n" + CombatStats(a) +
            Loc.T("UI.Commands.Profile.02", a.Hunger, a.Mp, a.MaxMp, PartVitals(a)) +
            $"{Sim.Statuses(a, false)}\n{Sim.HealthSummary(a)}" +
            (a.Skills.Count == 0 ? "" : Loc.T("UI.Commands.Profile.03") + string.Join(Loc.T("UI.Commands.Profile.04"), a.Skills.Select(s => SpellKnowledge.Label(a, s)))) +
            (a.Passives.Count == 0 ? "" : Loc.T("UI.Commands.Profile.05") + Passives.Describe(a) + "\n" + string.Join("\n", Passives.Details(a))) +
            Family.Profile(a, g) + Detention.Profile(a);
    }
    void Party() => Open(Loc.T("UI.Commands.Party.01", g.Generation), new[] { P }.Concat(g.Actors.Where(a => a.Companion && a.Alive)).Select(a =>
        Perception.Hidden(g, a) ? new Row(Loc.T("UI.Commands.Party.02"), Profile(a), null, Dim) : new Row(a.DisplayName(g), Profile(a), a == P ? () => Pack() : () => { if (a.Distance(P) <= 1) Meet(a); else Atlas(a.X, a.Y, a.DisplayName(g)); }, a.Color)).Append(new Row(Loc.T("UI.Commands.Party.03"), AttributesOf(s => Stats.Value(P, s)) + Loc.T("UI.Commands.Party.04"), () => Abilities(0, Party), Gold))
        .Append(new Row(Loc.T("UI.Commands.Party.05"), Family.Profile(P, g), FamilyBook))
        .Append(new Row(Loc.T("UI.Commands.Party.06"), Loc.T("UI.Commands.Party.07"), PrisonMenu, Gold)));
    void Interact()
    {
        var nearby = Visible(1).ToList();
        if (nearby.Count == 0) { ActionMenu(false); return; }
        if (nearby.Count == 1) { Meet(nearby[0]); return; }
        Open(Loc.T("UI.Commands.Interact.01"), nearby.Select(a => new Row(a.DisplayName(g) + "   " + JobName(a), Profile(a), () => Meet(a), a.Color)));
    }
    void Meet(Actor a)
    {
        if (Perception.Hidden(g, a)) { g.Log(Loc.T("Log.Commands.Meet.01")); return; }
        var menu = new List<Row>();
        string data = Profile(a);
        if (a.Detained) { CaptiveMenu(a); return; }
        if (a.Unconscious) menu.Add(new(Loc.T("UI.Commands.Meet.01"), data, null, Coral));
        else
        {
            RoadActions(a, menu);
            if (a.Role == Role.Animal && !a.Companion && a.CaravanId == 0)
                menu.Add(new(Loc.T("UI.Commands.Meet.02"), Loc.T("UI.Commands.Meet.03", Talents.Level(P, Talent.調教), TameChance(a)) + data, () => Act(() => Society.Tame(g, a)), Moss));
            if (!a.Hostile && Justice.Refuses(g, a))
                menu.Add(new(a.Flight != null ? Loc.T("UI.Commands.Meet.04") : Loc.T("UI.Commands.Meet.05"),
                    (a.Flight != null ? Loc.T("UI.Commands.Meet.06") : Loc.T("UI.Commands.Meet.07")) +
                    "\n\n" + data, null, Coral));
            else if (!a.Hostile && a.Role != Role.Beast)
            {
                if (a.Role == Role.Captive) menu.Add(new(Loc.T("UI.Commands.Meet.08"), data, () => Act(() => Society.Rescue(g, a)), Aqua));
                else if (a.Role != Role.Animal)
                    menu.Add(new(Loc.T("UI.Commands.Meet.09"), data, () => Act(() => Society.Talk(g, a)), Aqua));
                InformantActions(a, menu);
                menu.AddRange(ServiceRows(a, null));
                if (a.Role == Role.Merchant)
                {
                    MarketActions(a, menu);
                    if (a.Facility == Facility.Magic) MageCharge(a, menu);
                    menu.Add(new(Loc.T("UI.Commands.Meet.10"), data, () => Identify(false, () => Meet(a))));
                }
                if (a.Role == Role.Recruit && !a.Companion) menu.Add(new(Loc.T("UI.Commands.Meet.11"), data, () => Act(() => Society.Recruit(g, a)), Moss));
                if (a.Facility is Facility.Hall or Facility.Temple or Facility.Church or Facility.Inn)
                    menu.Add(new(Facilities[(int)a.Facility] + Loc.T("UI.Commands.Meet.12"), data, () => Civic(a.Facility), Gold));
                if (a.Companion || a.Role != Role.Animal) menu.Add(new(Loc.T("UI.Commands.Meet.13"), data, () => Act(() => Society.Gift(g, a))));
            }
            if (!Justice.Refuses(g, a))
            {
                CookingLesson(a, menu);
                SmithingLesson(a, menu);
                ErrandActions(a, menu);
                ConstructionActions(a, menu);
                FamilyActions(a, menu);
            }
        }
        CaptureOptions(a, menu);
        Item? weapon = P.Weapon is { Durability: > 0 } ? P.Weapon :
            Gear.At(P, WearSlot.OffHand) is { Durability: > 0 } left ? left : null;
        string aim = CreatureLore.Certain(g, a) ? Loc.T("UI.Commands.Meet.14", Sim.PhysicalContest(P, a, weapon).Chance) : Loc.T("UI.Commands.Meet.15");
        menu.Add(new(Loc.T("UI.Commands.Meet.16"), aim + "\n\n" + data, () => Attack(a, false), Coral));
        Open($"{a.DisplayName(g)}   /   {JobName(a)}   {Facilities[(int)a.Facility]}", menu);
    }
    void Attack(Actor a, bool spell, Action? cancel = null)
    {
        void Hit() => Act(() => spell ? Sim.Cast(g, a) : Sim.Attack(g, a));
        cancel ??= a.Hostile ? CloseMenu : () => Meet(a);
        CheckStrike(a, Hit, cancel, spell ? "火矢" : null, spell && SpellKnowledge.Unknown(P, "火矢"));
    }
}
