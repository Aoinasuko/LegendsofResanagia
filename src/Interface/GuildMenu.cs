using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void GuildMenu()
    {
        if (P.Z != 0 || Local is not { IsTown: true } town)
        {
            g.Log(Loc.T("Log.GuildMenu.GuildMenu.01"));
            return;
        }
        if (Justice.Wanted(g, town.Id))
        {
            g.Log(Loc.T("Log.GuildMenu.GuildMenu.02"));
            return;
        }
        var branches = Guilds.Branches(g, town).Select(b =>
        {
            var rule = Guilds.Rules[b.Guild];
            string description = rule.Service switch
            {
                GuildService.Custom => Loc.T("Services.Hall", rule.Name),
                GuildService.Training => Loc.T("UI.GuildMenu.GuildMenu.01", rule.Fee, rule.Turns),
                GuildService.Magic => Loc.T("UI.GuildMenu.GuildMenu.02", rule.Stock, b.Goods.Count, DeliveryText(b), rule.Fee),
                _ => Loc.T("UI.GuildMenu.GuildMenu.03", rule.Fee)
            };
            void Visit()
            {
                switch (rule.Service)
                {
                    case GuildService.Training: TrainingHall(b, rule); break;
                    case GuildService.Magic: SpellHall(b, rule); break;
                    case GuildService.Custom: ServiceHall(b, rule); break;
                    case GuildService.Fence: ThievesHall(b, rule); break;
                }
            }
            return new Row(rule.Name, description, Visit,
                rule.Service == GuildService.Training ? Gold : rule.Service == GuildService.Magic ? Sky : Lilac);
        }).ToList();
        if (branches.Count == 0) branches.Add(new(Loc.T("UI.GuildMenu.GuildMenu.04"), Loc.T("UI.GuildMenu.GuildMenu.05")));
        Open(Loc.T("UI.GuildMenu.GuildMenu.06", town.Name, P.Gold), branches,
            null, 0, Loc.T("UI.GuildMenu.GuildMenu.07"));
    }

    string DeliveryText(Branch b) => Loc.T("UI.GuildMenu.DeliveryText.01", Math.Max(0, b.Delivery - Markets.Date(g)));

    void TrainingHall(Branch b, GuildRule rule)
    {
        var choices = ItemDefinitions.All.Values.Where(d => d.Kind == Kind.Weapon).Select(weapon =>
        {
            int level = Society.WeaponLevel(P, weapon.Id);
            int rate = Guilds.PracticeBonus(g, P, weapon.Id) + 1;
            decimal gain = SkillDefinitions.Weapon(weapon.Id)!.For(P).Rate / 100m;
            var terms = P.Lessons.Where(l => l.WeaponId == weapon.Id && l.End > g.Turn)
                .OrderBy(l => l.End).Select(l => l.End - g.Turn).ToList();
            string active = terms.Count == 0 ? Loc.T("UI.GuildMenu.TrainingHall.01") :
                Loc.T("UI.GuildMenu.TrainingHall.02", terms.Count, terms[0]);
            string details = Loc.T("UI.GuildMenu.TrainingHall.03", level, active) +
                (level == Society.MaxWeaponLevel ? Loc.T("UI.GuildMenu.TrainingHall.04") :
                Loc.T("UI.GuildMenu.TrainingHall.05", rule.Fee, rule.Turns) +
                Loc.T("UI.GuildMenu.TrainingHall.06", gain * rate, gain * (rate + 1)) +
                Loc.T("UI.GuildMenu.TrainingHall.07"));
            return new Row(Loc.T("UI.GuildMenu.TrainingHall.08", Column(weapon.Name, 12), level, rate), details,
                level >= Society.MaxWeaponLevel ? null : () => Act(() => Guilds.Train(g, b, weapon)), rate > 1 ? Gold : Paper);
        });
        Open(Loc.T("UI.GuildMenu.TrainingHall.09", rule.Name, P.Gold), choices, GuildMenu, 0,
            Loc.T("UI.GuildMenu.TrainingHall.10", rule.Fee));
    }

    string SpellUse(string effect) => Discipline.Spell(g, effect) is { } f ? Arcana.Summary(g, f) : effect switch
    {
        "火矢" => Loc.T("UI.GuildMenu.SpellUse.01"),
        "治癒" => Loc.T("UI.GuildMenu.SpellUse.02"),
        "灯明" => Loc.T("UI.GuildMenu.SpellUse.03"),
        "守護" => Loc.T("UI.GuildMenu.SpellUse.04"),
        "鑑定" => Loc.T("UI.GuildMenu.SpellUse.05"),
        _ => Spellcraft.Details(effect)
    };

    void SpellHall(Branch b, GuildRule rule, int tab = 0)
    {
        string[] names = [Loc.T("UI.GuildMenu.SpellHall.01"), Loc.T("UI.GuildMenu.SpellHall.02"), Loc.T("UI.GuildMenu.SpellHall.03")];
        string pending = b.Order == "" ? "" : Loc.T("UI.GuildMenu.SpellHall.06", b.Order, (b.Requested == Kind.Book ? Loc.T("UI.GuildMenu.SpellHall.04") : Loc.T("UI.GuildMenu.SpellHall.05")));
        string timing = DeliveryText(b) + pending;
        string Learned(string spell) => !SpellKnowledge.Unknown(P, spell) && P.SpellRanks.TryGetValue(spell, out int rank)
            ? Loc.T("UI.GuildMenu.Learned.01", rank) : Loc.T("UI.GuildMenu.Learned.02");
        var choices = new List<Row>();
        if (tab == 0)
        {
            foreach (var item in b.Goods)
            {
                string use = item.Kind == Kind.Book ?
                    Loc.T("UI.GuildMenu.SpellHall.07", item.ReadsLeft, item.MaxReads, ReadingNotes(item)) :
                    Loc.T("UI.GuildMenu.SpellHall.08");
                var details = Loc.T("UI.GuildMenu.SpellHall.09", timing, Learned(item.Effect), item.Power, use) +
                    (item.Formula is { Spell: true } f ? Arcana.Summary(g, f, item.Power) : SpellUse(item.Effect)) + Loc.T("UI.GuildMenu.SpellHall.10", Inventory.Kg(item.Weight));
                choices.Add(new($"{Column(item.Label, 32)}{item.Price,3} G", item.Identified ? details : ItemText(item),
                    () => Act(() => Guilds.Buy(g, b, item)), Hue(item)));
            }
            if (choices.Count == 0) choices.Add(new(Loc.T("UI.GuildMenu.SpellHall.11"), timing + Loc.T("UI.GuildMenu.SpellHall.12")));
        }
        else
        {
            Kind kind = tab == 1 ? Kind.Book : Kind.Scroll;
            foreach (string spell in Guilds.Catalogue(g))
            {
                string terms = b.Order == "" ?
                    Loc.T("UI.GuildMenu.SpellHall.13", rule.Fee) :
                    Loc.T("UI.GuildMenu.SpellHall.14");
                string details = $"{timing}\n\n{terms}\n\n{Learned(spell)}\n{SpellUse(spell)}";
                choices.Add(new(spell + (kind == Kind.Book ? Loc.T("UI.GuildMenu.SpellHall.15") : Loc.T("UI.GuildMenu.SpellHall.16")), details,
                    b.Order == "" ? () => Act(() => Guilds.Order(g, b, spell, kind)) : null,
                    spell == b.Order && kind == b.Requested ? Gold : b.Order == "" ? Sky : Dim));
            }
        }
        Open($"{rule.Name}    /    {names[tab]}    /    {P.Gold} G", choices, GuildMenu, 0,
            Loc.T("UI.GuildMenu.SpellHall.17"), () => SpellHall(b, rule, Cycle(tab + TabStep, 3)));
    }

    void ThievesHall(Branch b, GuildRule rule, bool captives = false)
    {
        void Back() => ThievesHall(b, rule, captives);
        var choices = new List<Row>();
        if (!captives)
        {
            foreach (var item in P.Bag.Where(i => !Markets.Unpaid(i) && i.Kind is not (Kind.Blood or Kind.Gold) && i.Contents.Count == 0)
                         .OrderByDescending(i => i.Stolen))
            {
                int value = Guilds.Value(item);
                string details = Loc.T("UI.GuildMenu.ThievesHall.01", value) + ItemText(item, true);
                choices.Add(new($"{Markets.Tag(item)}{item.Label}   {value} G", details, () =>
                    Confirm(item.Label + Loc.T("UI.GuildMenu.ThievesHall.02"), details, () => Act(() => Guilds.Fence(g, b, item)), Back), Hue(item)));
            }
            if (choices.Count == 0)
                choices.Add(new(Loc.T("UI.GuildMenu.ThievesHall.03"), Loc.T("UI.GuildMenu.ThievesHall.04")));
        }
        else
        {
            foreach (var person in b.People.Where(Family.Adult))
            {
                int basePrice = Guilds.Price(person);
                int total = basePrice + rule.Fee;
                string details = Loc.T("UI.GuildMenu.ThievesHall.05", Loc.Label(person.Species), person.Age, Family.SexName(person.Sex), person.Description) +
                    (CreatureLore.Certain(g, person) ? Loc.T("UI.GuildMenu.ThievesHall.06", person.Attack + Society.Attack(person), person.Defense + Society.Defense(person), Sim.Speed(person), person.MaxHp.Sum()) : "") +
                    Loc.T("UI.GuildMenu.ThievesHall.07", basePrice, rule.Fee, total) +
                    Loc.T("UI.GuildMenu.ThievesHall.08") + DeliveryText(b);
                choices.Add(new($"{person.Name}    {total} G", details, () =>
                    Confirm(person.Name + Loc.T("UI.GuildMenu.ThievesHall.09"), details, () => Act(() => Guilds.Purchase(g, b, person)), Back), Gold));
            }
            if (choices.Count == 0) choices.Add(new(Loc.T("UI.GuildMenu.ThievesHall.10"), DeliveryText(b)));
        }
        Open($"{rule.Name}    /    {(captives ? Loc.T("UI.GuildMenu.ThievesHall.11") : Loc.T("UI.GuildMenu.ThievesHall.12"))}    /    {P.Gold} G", choices,
            GuildMenu, 0, Loc.T("UI.GuildMenu.ThievesHall.13"), () => ThievesHall(b, rule, !captives));
    }
}
