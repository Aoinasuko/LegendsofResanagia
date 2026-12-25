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
                Confirm("罠のある床へ進む", TrapInfo(trap) + "\n\n踏み込むと罠が発動する。", Move);
            else Move();
            return;
        }
        var command = k | (shift ? Keys.Shift : Keys.None);
        if (InspectKey(command)) command = Keys.X;
        if (LogKey(command)) command = Keys.L;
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
            case Keys.U: if (P.Z != 0) TowardSurface(); else if (g.MarkX >= 0) Travel(g.MarkX, g.MarkY); else g.Log("[M] 世界地図で目印を付けよう。"); break;
            case Keys.Shift | Keys.H: History(); break;
            case Keys.J: Journal(); break;
            case Keys.P: Party(); break;
            case Keys.N: Abilities(); break;
            case Keys.L: OpenLog(); break;
            case Keys.X: StartInspect(P.X, P.Y); break;
            case Keys.Escape: Pause(); break;
        }
    }
    void Act(Func<bool> command, bool tick = true)
    {
        bool wasWon = g.Won;
        CloseMenu();
        int speed = Sim.Speed(P);
        if (Sim.Immobilized(P))
        {
            route.Clear();
            g.Log(P.Unconscious ? Sim.VitalStatus(P) + "。時間が過ぎた。" : "体を動かせない。時間が過ぎた。");
            Sim.Tick(g);
        }
        else if (command())
        {
            Markets.Moved(g);
            Detention.Follow(g);
            if (tick && P.Alive && g.Won == wasWon) Sim.SpendAction(g, speed);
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
        string origin = i.Origin.Length > 0 && (carried || i.Identified) ? $"\n\n来歴    {i.Year}年\n{i.Origin}" : "";
        string mass = (i.Trap is { Found: true } trap ? TrapInfo(trap) + "\n\n" : "") +
            Markets.Tag(i) + Inventory.Kg(Inventory.Mass(i));
        if (i.Kind == Kind.Book && i.Effect != "白紙") mass += $"\n読める回数    残り {i.ReadsLeft} / {i.MaxReads} 回";
        if (!i.Identified)
        {
            string appearance = i.NameKnown && i.Appearance.Length > 0 && i.Appearance != i.Label
                ? "\n外見    " + i.Appearance : "";
            return mass + appearance + "\n" + Society.Describe(i) + origin;
        }
        string text = $"{Rarities[(int)i.Rarity]}    品物 Lv {i.Level}";
        if (i.Kind is Kind.Weapon or Kind.Armor && MaterialDefinitions.Of(i) is { } m &&
            ItemDefinitions.All.TryGetValue(i.BaseId, out var def))
        {
            string alternate = def.FullName(m, i.Name.EndsWith(m.Kana + def.Kana, StringComparison.Ordinal) ? 0 : 2);
            text += $"    {alternate}\n材質補正  {i.Effect}{i.MaterialBonus:+0;-0;±0}";
        }
        else if (i.Material.Length > 0) text += $"    材質  {i.Material}";
        text += "    " + mass + "\n\n" + Society.Describe(i);
        if (i.Kind is Kind.Weapon or Kind.Armor) text += "\n" + Gear.Details(i);
        if (i.Recipe.Length > 0 && i.Effect is not ("水" or "毒液" or "白紙"))
        {
            string year = i.Origin.Length == 0 ? $"{i.Year}年  " : "";
            text += $"\n\n{year}{i.Appearance}\n製法  {i.Recipe}";
        }
        return text + origin;
    }
    void Pack(int index = 0)
    {
        var gear = Gear.Equipped(P).Select(i => (Item: i, Count: 1));
        var entries = gear.Concat(Inventory.Stacks(P.Bag)).Select((entry, j) =>
        {
            var item = entry.Item;
            string prefix = P.Bag.Contains(item) ? "   " : "装 ";
            string label = prefix + Symbol(item) + "  " + item.Label + (entry.Count > 1 ? $"  ×{entry.Count}" : "");
            if (item.Kind == Kind.Book && item.Effect != "白紙") label += $"   {item.ReadsLeft}/{item.MaxReads}回";
            string details = ReadingNotes(item) + ItemText(item, true) + Nutrition.Preview(P, item) + ScrollPreview(item);
            if (item.Kind == Kind.Arrow && P.QuiverId == item.Id) details = "◆ 選択中の矢\n" + details;
            if (entry.Count > 1) details += $"\n合計  {Inventory.Kg(entry.Count * item.Weight)}";
            if (!P.Bag.Contains(item)) details = Gear.SlotLabel(P, item) + "\n" + details;
            return new Row(label, details, () => ItemMenu(item, j), Hue(item));
        });
        Open($"持ち物  {Society.StackCount(P)}/27   {Inventory.Kg(Society.LoadGrams(P))} / 30 kg    速度 {Sim.Speed(P)}    {P.Gold} G",
            entries, null, index, "装  装備中    Enter  操作・来歴・博物館");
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
        else if (i.Kind == Kind.Container)
        {
            actions.Add(new("開く", details, () => OpenContainer(i, () => ItemMenu(i, index))));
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
        else if (i.Kind == Kind.Scroll && i.Effect == Wands.ChargeSpell && i.WonderId.Length == 0)
            actions.Add(new("読む", UseNotes(i) + details, () => ChargeMenu(() => ItemMenu(i, index), scroll: i), Aqua));
        else if (i.Kind == Kind.Seed)
            actions.Add(new("種をまく", details, () => ItemSubmenu(() => PlantSeedMenu(i)), Moss));
        else if (i.Kind == Kind.Arrow) AddArrowOptions(i, actions);
        else if (Smithing.IsBench(i))
            actions.Add(new("ここに設置する", details + "\n\n[Shift+F] 設置後、足元か隣の作業台を使える。", () => Act(() => Society.Drop(g, i)), Gold));
        else if (i.Kind == Kind.Resource)
        {
            if (Discipline.Contents(g, i) is { } liquid)
                actions.Add(new("液体を飲む", details + "\n\n" + Flora.Amount(liquid.Effect, liquid.Power),
                    () => Act(() => Discipline.Drink(g, i)), Aqua));
            actions.Add(new("製作を開く", details, () => ItemSubmenu(CraftMenu), Gold));
        }
        else if (Mining.IsTool(i)) actions.Add(new("伐採・採掘", details, StartDig, Gold));
        else if (Restoration.IsProsthesis(i)) ProsthesisActions(i, actions, details);
        else if (Cooking.Knife(i))
            actions.Add(new("意識不明の相手を解体する", details, Cooking.ReadyKnife(i) ?
                () => KnifeMenu(i, ResumeItemMenu()) : null, Cooking.ReadyKnife(i) ? Coral : Dim));
        else if (i.Kind == Kind.Corpse) ButcherAction(i, actions);
        else if (i.Kind is Kind.Tool or Kind.Ingredient)
            actions.Add(new("食材と料理", details, () => ItemSubmenu(CookingMenu), Gold));
        else if (i.Kind == Kind.Sign) SignActions(i, actions);
        else if (i.Kind == Kind.Cage) actions.Add(new("ここに設置する", "床に置いた檻は [P] の「捕虜と待遇」から使える。", () => Act(() => Society.Drop(g, i)), Gold));
        else if (i.Kind is not (Kind.Blood or Kind.Material) && !Arrows.Oil(i.Effect) && i.Effect != "白紙")
            actions.Add(new(UseVerb(i.Kind) ?? "使う", UseNotes(i) + details, Use, Hue(i)));
        if (i.Identified && i.Kind == Kind.Potion && i.Formula is { Spell: false })
            actions.Add(new("投げる・撒く", "投げると1本消費し、自分や中立の人も巻き込む。飲んだ場合は滞在効果が出ない。\n\n" + details, () => AimPotion(i, index), Aqua));
        if (CanApplyToArrow(i)) actions.Add(new("矢に塗る", CoatingNotes(i) + "\n\n薬1本で選んだ束の矢を加工する。", () => PickShaft(i), Gold));
        else if (i.Identified && Arrows.Oil(i.Effect))
            actions.Add(new("矢に塗る", "薬の付いていない矢が必要。\n\n" + details, null, Dim));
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
                actions.Add(new($"魔法で鑑定する   {StockLabel("鑑定")}   {CastPrice(cost)}", StockNotes("鑑定") + warning + details,
                    !ready ? null : () => ConfirmCastCost("鑑定", () => Act(() => Society.Identify(g, i, true)), ResumeItemMenu()),
                    !ready ? Dim : loss == 0 ? Paper : Coral));
            }
            actions.Add(new("商人に鑑定を依頼   8 G", details, () => Act(() => Society.Identify(g, i, false))));
        }
        if (i.Identified && i.Formula is { } research)
            actions.Add(new("研究の系譜を見る", ResearchNotes(research), () => ResearchLine(research, () => ItemMenu(i, index)), Aqua));
        if (i.Identified && i.Rarity == Rarity.Unique)
            actions.Add(new("博物館に登録", "世界を作り直してもタイトルの博物館からこの記録を読める。現物は手元に残る。\n\n" + details,
                () => RegisterItem(i), Aqua));
        if (P.Bag.Contains(i) && i.Kind != Kind.Blood)
            actions.Add(new("地面に置く", details, () => Act(() => Society.Drop(g, i)), Dim));
        if (i.Origin.Length > 0)
            actions.Add(new("製作の歴史を見る", details,
                () => History(itemId: i.Id, cancel: () => ItemMenu(i, index)), Gold));
        Open(i.Label, actions, () => Pack(index));
    }
    void Shop(Actor a, bool selling = false)
    {
        string tribute = a.CaravanId != 0 ? "" : g.Site(a.SiteId)?.Tribute ?? "";
        var funds = tribute.Length == 0 ? $"{P.Gold} G" : $"所持  {tribute} × {P.Bag.Count(i => i.Name == tribute)}";
        Open($"{a.Name}    /    {(selling ? "売る" : tribute == "" ? "買う" : "物々交換")}    /    {funds}", (selling ? P.Bag : a.Bag).Select(i =>
            new Row(i.Label + "    " + (selling ? $"{Society.Sale(i)}G" : Society.Cost(g, a, i)), ReadingNotes(i) + ItemText(i),
                () => Act(() => selling ? Society.Sell(g, a, i) : Society.Buy(g, a, i)), Hue(i))), () => Meet(a), 0,
            tribute == "" ? "[Tab] 買う / 売る" : "この里では金貨を使えない", tribute == "" ? () => Shop(a, !selling) : null);
    }
    IEnumerable<Item> Appraisable() => P.Bag.Concat(Gear.Equipped(P)).Where(i => !i.Identified && !Markets.Unpaid(i));

    void Identify(bool magic, Action cancel)
    {
        Open(magic ? $"鑑定    /    {CastPrice(Talents.Cost(P, "鑑定"))}" : "商人の鑑定    /    8 G", Appraisable().Select(i =>
            new Row((P.Bag.Contains(i) ? "" : "装  ") + i.Label, ItemText(i), () => Act(() => Society.Identify(g, i, magic)))), cancel);
    }
    void Spells() => Spells(0);
    void Spells(int selected)
    {
        if (P.Skills.Count == 0) { g.Log("まだ術を知らない。[I] で魔法書を読もう。"); return; }
        Open($"習得した魔法    /    {P.Mp} MP    /    {Sim.VitalStatus(P)}", P.Skills.Select((s, index) =>
        {
            int cost = Talents.Cost(P, s);
            int burden = Mana.VitalCost(P, cost);
            bool available = CanCast(s);
            string label = $"{SpellKnowledge.Label(P, s)}   {StockLabel(s)}   {CastPrice(cost)}    Lv {Talents.SpellLevel(P, s)}";
            string detail = SpellSummary(s);
            if (!SpellKnowledge.Unknown(P, s)) detail += "\n\n" + (s switch
            {
                "鑑定" => "品物の正体を明かす。",
                "治癒" => "全身、部位、個別の傷を選んで癒す。",
                "守護" => "全身と所持品を一時的に保護する。",
                "灯明" => "夜道を照らす。",
                "火矢" => "視界内の相手に火を放つ。射程は８歩。",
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
        if (P.Silenced > 0) return "沈黙中";
        if (!Mana.CanPay(g, P, cost)) return $"{cost} MP  MP不足で発動不可";
        int loss = Mana.VitalCost(P, cost);
        return $"{cost} MP" + (loss > 0 ? $"  全体HP −{loss}" : "");
    }

    string CastWarning(int cost)
    {
        if (P.Silenced > 0) return $"沈黙中のため詠唱できない。残り {P.Silenced} ターン。";
        if (!Mana.CanPay(g, P, cost)) return "MP不足で発動不可。全体HPがないため、不足分を補えない。";
        int loss = Mana.VitalCost(P, cost);
        return $"MP が {cost - P.Mp} 不足。発動時に全体HPを {loss} 失う。" +
            (loss >= P.VitalHp ? "\n意識を失うおそれがある。" : "");
    }

    void ConfirmCastCost(string spell, Action cast, Action cancel)
    {
        if (!SpellStock.Check(g, P, spell)) { cancel(); return; }
        int cost = Talents.Cost(P, spell);
        if (!Mana.CanPay(g, P, cost)) { g.Log(CastWarning(cost)); cancel(); return; }
        if (Mana.VitalCost(P, cost) == 0) { cast(); return; }
        string info = $"{SpellKnowledge.Label(P, spell)}    {CastPrice(cost)}\n{Sim.VitalStatus(P)}\n\n{CastWarning(cost)}";
        if (SpellKnowledge.Unknown(P, spell)) info += "\n効果はまだ分からない。";
        Confirm("全体HPを使って唱える", info + "\n\n詠唱を続けますか？", cast, cancel);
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
            Open(label + (unknown ? "の対象" : "の標的"), Visible(range).Select(a =>
                new Row(a.Name, $"射程 {range} 歩    {CastPrice(Talents.Cost(P, s))}\n\n" + Profile(a), () =>
                {
                    if (s == "火矢") Attack(a, true, Back);
                    else CheckStrike(a, () => Act(() => Spellcraft.Cast(g, a, s)), Back, s, unknown);
                }, a.Hostile ? Coral : Paper)), Back);
        }
        else if (unknown && s is ("鑑定" or Wands.ChargeSpell))
        {
            var items = s == "鑑定" ? Appraisable() : P.Bag.Where(Wands.NeedsCharge);
            Open(label + "    /    持ち物を選ぶ", items.Select(i =>
                new Row((P.Bag.Contains(i) ? "" : "装  ") + i.Label, CastPrice(Talents.Cost(P, s)) +
                    "\n\nこの品を対象に唱える。効果はまだ分からない。",
                    () => Act(() => s == "鑑定" ? Society.Identify(g, i, true) : Wands.Recharge(g, P, i))))
                .DefaultIfEmpty(new Row("対象なし", "今の持ち物や装備には唱えられる品がない。", Back, Dim)), Back);
        }
        else if (unknown && Mana.VitalCost(P, Talents.Cost(P, s)) == 0)
            Confirm(label + "を唱える", $"{CastPrice(Talents.Cost(P, s))}\n\n効果はまだ分からない。詠唱しますか？", Invoke, Back);
        else if (unknown) Invoke();
        else if (s == "鑑定") Identify(true, Back);
        else if (s == Wands.ChargeSpell) ChargeMenu(Back);
        else if (s == "治癒") Healing(Invoke, Back);
        else Invoke();
    }
    void Rest(bool inn = false)
    {
        if (Here.Aquatic) { g.Log("水から上がって休もう。"); return; }
        Open(inn ? "宿屋   /   一泊 5 G" : "休息", new[] { 1, 3, 6, 8, 12 }.Select(hours =>
            new Row(hours + " 時間眠る", "睡眠中は部位のHPとMPが回復する。\n\n時間は通常通り進み、空腹も進む。攻撃を受けると目覚める。" +
                (Construction.Bed(g, P) ? "\n\nベッドで眠ると、自然治癒の回数が倍になる。" : "") +
                (inn ? "\n\n宿代には食事が含まれる。" : "\n\n夜の野外では捕食者に注意。"), () => Act(() =>
                {
                    if (inn) { if (P.Gold < 5) { g.Log("宿代が足りない。"); return false; } P.Gold -= 5; P.Hunger = 100; }
                    Sim.Sleep(g, hours); return true;
                }, false))));
    }
    string Profile(Actor a)
    {
        if (a != P) return CreatureProfile(a);
        return $"{a.Glyph}   {a.Species}   Lv {a.Level}   {JobName(a)}   {(a.Age != "" ? a.Age + "歳" : "")}\n" +
            Sim.VitalStatus(a) + "\n" + FailureWarning(a) + $"{a.Description}\n{a.Background}\n\n" + CombatStats(a) +
            $"   満腹 {a.Hunger}%   MP {a.Mp}/{a.MaxMp}\n\n{PartVitals(a)}\n\n" +
            $"{Sim.Statuses(a, false)}\n{Sim.HealthSummary(a)}" +
            (a.Skills.Count == 0 ? "" : "\n技    " + string.Join("・", a.Skills.Select(s => SpellKnowledge.Label(a, s)))) +
            (a.Passives.Count == 0 ? "" : "\n先天能力    " + Passives.Describe(a) + "\n" + string.Join("\n", Passives.Details(a))) +
            Family.Profile(a, g) + Detention.Profile(a);
    }
    void Party() => Open($"一行    /    第{g.Generation}代", new[] { P }.Concat(g.Actors.Where(a => a.Companion && a.Alive)).Select(a =>
        Perception.Hidden(g, a) ? new Row("何か", Profile(a), null, Dim) : new Row(a.Name, Profile(a), a == P ? () => Pack() : () => { if (a.Distance(P) <= 1) Meet(a); else Atlas(a.X, a.Y, a.Name); }, a.Color)).Append(new Row("能力と技能", AttributesOf(s => Stats.Value(P, s)) + "\n\n[N] 経験・補正・技能と呪文の熟練度を確認する。", () => Abilities(0, Party), Gold))
        .Append(new Row("家系と婚姻", Family.Profile(P, g), FamilyBook))
        .Append(new Row("捕虜と待遇", "拘束・収容・面会・待遇を確認する。", PrisonMenu, Gold)));
    void Interact()
    {
        var nearby = Visible(1).ToList();
        if (nearby.Count == 0) { ActionMenu(false); return; }
        if (nearby.Count == 1) { Meet(nearby[0]); return; }
        Open("話しかける相手", nearby.Select(a => new Row(a.Name + "   " + JobName(a), Profile(a), () => Meet(a), a.Color)));
    }
    void Meet(Actor a)
    {
        if (Perception.Hidden(g, a)) { g.Log("何かがいるが、姿を捉えられない。"); return; }
        var menu = new List<Row>();
        string data = Profile(a);
        if (a.Detained) { CaptiveMenu(a); return; }
        if (a.Unconscious) menu.Add(new("意識がない", data, null, Coral));
        else
        {
            RoadActions(a, menu);
            if (a.Role == Role.Animal && !a.Companion && a.CaravanId == 0)
                menu.Add(new("手なずける   食料 1", $"調教 Lv {Talents.Level(P, Talent.調教)}    懐く確率 {TameChance(a)}%\n\n" + data, () => Act(() => Society.Tame(g, a)), Moss));
            if (!a.Hostile && Justice.Refuses(g, a))
                menu.Add(new(a.Flight != null ? "必死に逃げている" : "「ここから出て行け！」",
                    (a.Flight != null ? "避難先で襲撃のことを伝えるつもりだ。" : "集落を襲った噂が広まり、取引を断られた。") +
                    "\n\n" + data, null, Coral));
            else if (!a.Hostile && a.Role != Role.Beast)
            {
                if (a.Role == Role.Captive) menu.Add(new("縄を解いて救出する", data, () => Act(() => Society.Rescue(g, a)), Aqua));
                else if (a.Role != Role.Animal)
                    menu.Add(new("噂話を聞く", data, () => Act(() => Society.Talk(g, a)), Aqua));
                InformantActions(a, menu);
                if (a.Role == Role.Merchant)
                {
                    MarketActions(a, menu);
                    if (a.Facility == Facility.Magic) MageCharge(a, menu);
                    menu.Add(new("鑑定を依頼   8 G", data, () => Identify(false, () => Meet(a))));
                }
                if (a.Role == Role.Recruit && !a.Companion) menu.Add(new("仲間に誘う   35 G", data, () => Act(() => Society.Recruit(g, a)), Moss));
                if (a.Facility is Facility.Hall or Facility.Temple or Facility.Church or Facility.Inn)
                    menu.Add(new(Facilities[(int)a.Facility] + "を利用", data, () => Civic(a.Facility), Gold));
                if (a.Companion || a.Role != Role.Animal) menu.Add(new("食べ物を渡す", data, () => Act(() => Society.Gift(g, a))));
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
        string aim = CreatureLore.Certain(g, a) ? $"初撃の命中率 {Sim.PhysicalContest(P, a, weapon).Chance}%" : "初撃の命中率  不明";
        menu.Add(new("攻撃する", aim + "\n\n" + data, () => Attack(a, false), Coral));
        Open($"{a.Name}   /   {JobName(a)}   {Facilities[(int)a.Facility]}", menu);
    }
    void Attack(Actor a, bool spell, Action? cancel = null)
    {
        void Hit() => Act(() => spell ? Sim.Cast(g, a) : Sim.Attack(g, a));
        cancel ??= a.Hostile ? CloseMenu : () => Meet(a);
        CheckStrike(a, Hit, cancel, spell ? "火矢" : null, spell && SpellKnowledge.Unknown(P, "火矢"));
    }
}
