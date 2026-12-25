namespace Resanagia;

internal static partial class TownGossip
{
    internal static (string Key, string Text) Learn(Game g, Actor speaker, string previousKey)
    {
        var p = g.Player;
        // Choose the subject area first. A large bestiary or a mod's hundreds
        // of plants should not displace all the other kinds of conversation.
        List<Func<(string, string)>> offers = [];
        Func<(string, string)>? last = null;
        void Offer<T>(IEnumerable<T> pool, Func<T, string> key, Func<T, string> learn)
        {
            List<T> options = [];
            foreach (var candidate in pool)
            {
                if (previousKey.Length != 0 && key(candidate) == previousKey)
                    last = () => (previousKey, learn(candidate));
                else options.Add(candidate);
            }
            if (options.Count == 0) return;
            offers.Add(() =>
            {
                var chosen = g.Pick(options);
                return (key(chosen), learn(chosen));
            });
        }

        // Only public historical designs, never a hidden physical item. A
        // reference describes the prototype and does not appraise any copy.
        var designs = g.Catalog.Concat(g.Discoveries.Select(d => d.Product))
            .Where(i => i.Year <= g.Year && i.Rarity != Rarity.Unique && Journals.Reportable(i)).ToArray();
        var documented = g.StudyNotes.Select(n => n.Identity).ToHashSet();
        foreach (var held in p.Bag.Concat(Society.Equipped(p)))
            if (!Markets.Unpaid(held) && Journals.Reportable(held)) documented.Add(held.Identity);
        Offer(designs.Where(i => !documented.Contains(i.Identity)).DistinctBy(i => i.Identity), i => $"item/{i.Id}", i =>
        {
            BaseKnowledge.Learn(p, i);
            if (g.KnownItems.Add(i.Identity)) return Loc.T("Gossip.Knowledge.Recognize", i.Label);
            Journals.Remember(g, i);
            return Loc.T("Gossip.Knowledge.Reference", i.Label);
        });

        var spells = Discipline.Spells(g).Select(f => f.Name)
            .Concat(designs.Where(i => i.Kind == Kind.Book).Select(i => i.Effect))
            .Concat(p.UntriedSpells.Keys).Distinct();
        Offer(spells.Where(s => s is not ("" or "白紙" or "渡りの術") &&
            (!p.Skills.Contains(s) || SpellKnowledge.Unknown(p, s))), s => "spell/" + s, s =>
        {
            bool untried = p.UntriedSpells.TryGetValue(s, out int number);
            SpellKnowledge.LearnTheory(g, s);
            return untried ? Loc.T("Gossip.Knowledge.Reveal", number, Loc.Label(s)) :
                Loc.T("Gossip.Knowledge.Spell", Loc.Label(s));
        });

        var notes = p.FieldNotes.Select(n => n.Topic).ToHashSet();
        Offer(g.Plants.Where(b => !notes.Contains(b.Id)), b => "plant/" + b.Id, b =>
        {
            string name = Loc.Label(b.Name);
            if (PlantKnowledge.KnowsEffect(p, b))
            {
                PlantKnowledge.Record(p, PlantKnowledge.Note(b));
                return Loc.T("Gossip.Knowledge.Ecology", name);
            }
            PlantKnowledge.Record(p, PlantKnowledge.EffectNote(p, b) with { Title = Loc.T("Gossip.Knowledge.Note", name) });
            return Loc.T("Gossip.Knowledge.Effect", name, Flora.Amount(b.Effect, b.Power));
        });

        // Hearsay can deepen an existing sighting, never fabricate one or
        // reveal an invisible individual. Resanagia has its own witnesses.
        Offer(g.Actors.Where(a => a != speaker && a != p && a.Alive && a.Role != Role.Boss &&
            g.CreatureRecords.TryGetValue(a.Id, out var record) && record.Stage < 3 && !Perception.Hidden(g, a)),
            a => $"creature/{a.Id}", a =>
        {
            var record = g.CreatureRecords[a.Id];
            record.Stage++;
            return Loc.T("Gossip.Knowledge.Creature", record.Number, a.DisplayName(g), CreatureLore.Label(g, a));
        });

        // If only the previous subject remains, there is still a new fact to learn.
        return offers.Count > 0 ? g.Pick(offers)() : last?.Invoke() ?? ("", "");
    }
}
