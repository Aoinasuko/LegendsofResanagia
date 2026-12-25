namespace Resanagia;

// This is a permission on an actual, reachable object. The actor takes the
// original item. There is no second inventory or copy of its charges / wear.
internal static class Sharing
{
    public static bool Owned(Game g, Item box) =>
        g.Player.Id != 0 && box.BuilderId == g.Player.Id && Inventory.Accessible(g, box);
    public static bool Owned(Game g, Furnishing rack) =>
        g.Player.Id != 0 && rack.BuilderId == g.Player.Id && rack.Plan.Kind == BuildingKind.Rack &&
        g.Player.Distance(rack.X, rack.Y, rack.Z) <= 1 && Construction.At(g, rack.X, rack.Y, rack.Z) == rack;

    public static string Status(bool shared) => shared ? Loc.T("Text.Sharing.Status.01") : Loc.T("Text.Sharing.Status.02");
    public static bool Toggle(Game g, Item box)
    {
        if (!Owned(g, box)) return false;
        box.Shared = !box.Shared;
        g.Log(Loc.T("Log.Sharing.Toggle.01", box.Label, Status(box.Shared)));
        return true;
    }

    public static bool Toggle(Game g, Furnishing rack)
    {
        if (!Owned(g, rack)) return false;
        rack.Shared = !rack.Shared;
        g.Log(Loc.T("Log.Sharing.Toggle.01", rack.Name, Status(rack.Shared)));
        return true;
    }

    internal readonly record struct Store(int X, int Y, int Z, Item? Box, Furnishing? Rack)
    {
        internal IEnumerable<Item> Items => Box != null ? Box.Contents : Rack!.Suits.Values;
        internal bool Permitted(Game g, Actor a)
        {
            var p = g.Player;
            if (!a.Alive || a == p || a.Hostile || a.Detained || a.Sleep > 0 || Sim.Immobilized(a) ||
                p.Id == 0 || a.Z != Z || a.Flight != null || a.Rebel || a.CaravanId != 0) return false;
            if (Box != null)
            {
                if (!Box.Shared || Box.BuilderId != p.Id || Box.Kind != Kind.Container || Markets.Unpaid(Box) ||
                    !(p.Bag.Contains(Box) ? p.Distance(X, Y, Z) == 0 :
                        Box.X == X && Box.Y == Y && Box.Z == Z && g.Ground.Contains(Box))) return false;
            }
            else if (Rack == null || !Rack.Shared || Rack.BuilderId != p.Id ||
                Construction.At(g, X, Y, Z) != Rack || Rack.Plan.Kind != BuildingKind.Rack) return false;
            return a.Companion || a.Role is Role.Resident or Role.Merchant or Role.Recruit or Role.Guard &&
                g.At(X, Y, Z).SiteId == a.SiteId && g.Site(a.SiteId) is { IsTown: true, PlayerFounded: true } &&
                !Justice.Refuses(g, a);
        }
    }

    internal static IEnumerable<Store> Sources(Game g)
    {
        foreach (var box in g.Player.Bag)
            if (box.Shared && box.Contents.Count != 0) yield return new(g.Player.X, g.Player.Y, g.Player.Z, box, null);
        foreach (var box in g.Ground)
            if (box.Shared && box.Contents.Count != 0) yield return new(box.X, box.Y, box.Z, box, null);
        foreach (var rack in g.Furnishings.Values)
            if (rack.Shared && rack.Suits.Count != 0) yield return new(rack.X, rack.Y, rack.Z, null, rack);
    }

    static bool Upgrade(Actor a, Item i)
    {
        var slot = Gear.PreferredSlot(a, i);
        if (i.Durability <= 0 || (slot == WearSlot.Pet) != (a.Role == Role.Animal) ||
            Hands.Conflict(a, slot, i) != null) return false;
        var current = Gear.At(a, slot);
        return current == null || current.Durability <= 0 || Society.EquipmentPower(current) < Society.EquipmentPower(i);
    }

    static bool Wants(Game g, Actor a, Item i)
    {
        if (!i.Identified || Markets.Unpaid(i) || i.WonderId != "") return false;
        if (i.Kind == Kind.Food && a.Hunger <= 50)
        {
            var food = Cooking.Food(i);
            return food is not { Poison: > 0 } and not { Human: true } and not { Raw: true } &&
                food?.Doses?.Any(d => Discipline.Harmful(d.Effect)) != true;
        }
        if (i.Kind == Kind.Armor && Gear.Slot(i) == WearSlot.Pet) return Upgrade(a, i);
        if (a.Wits == Intellect.無し || Family.Child(a)) return false;
        if (i.Kind is Kind.Weapon or Kind.Armor) return Upgrade(a, i);
        if (i.Kind == Kind.Torch) return a.Torch == 0 && (g.Minute is < 360 or >= 1080 || a.Z < 0);
        if (i.Kind == Kind.Book) return a.Wits >= Intellect.人間並み && i.ReadsLeft > 0 &&
            a.SpellRanks.GetValueOrDefault(i.Effect) < i.Power;
        return Tactics.Useful(g, a, i) && !a.Bag.Exists(other => other.Kind == i.Kind && other.Effect == i.Effect &&
            (i.Kind != Kind.Wand || other.Charges > 0)) && Society.CanCarry(a, [i]);
    }

    internal static Item? Choose(Game g, Actor a, Store source) => source.Permitted(g, a)
        ? source.Items.FirstOrDefault(i => Wants(g, a, i)) : null;

    internal static bool Take(Game g, Actor a, Store source, Item i)
    {
        if (a.Distance(source.X, source.Y, source.Z) > 1 || !source.Permitted(g, a) ||
            !source.Items.Contains(i) || !Wants(g, a, i)) return false;
        if (i.Kind == Kind.Book)
        {
            // NPCs learn the spell once. Other readers can use the same volume.
            i.ReadCount++;
            if (i.ReadsLeft == 0) source.Box!.Contents.Remove(i);
            if (i.Formula != null) Arcana.Study(a, i.Formula);
            a.SpellRanks[i.Effect] = i.Power;
            if (!a.Skills.Contains(i.Effect)) a.Skills.Add(i.Effect);
            Talents.Train(g, a, Talent.読書);
            if (Sim.Witnessed(g, a, a))
                g.Log(Loc.T("Log.Sharing.Take.01", a.DisplayName(g), i.Label) + (i.ReadsLeft == 0 ? Loc.T("Log.Sharing.Take.02") : Loc.T("Log.Sharing.Take.03", i.ReadsLeft)));
            return true;
        }
        if (source.Box is { } box) box.Contents.Remove(i);
        else source.Rack!.Suits.Remove(Gear.Slot(i));
        if (Sim.Witnessed(g, a, a)) g.Log(Loc.T("Log.Sharing.Take.04", a.DisplayName(g), source.Box?.Label ?? source.Rack!.Name, i.Label));
        switch (i.Kind)
        {
            case Kind.Weapon:
            case Kind.Armor:
                var slot = Gear.PreferredSlot(a, i);
                var old = Gear.At(a, slot);
                if (old != null)
                {
                    if (source.Box != null) source.Box.Contents.Add(old);
                    else source.Rack!.Suits[slot] = old;
                }
                Gear.Set(a, slot, i);
                Stats.Refresh(a);
                if (old != null) ModHooks.Equipment(g, a, old, slot, false);
                ModHooks.Equipment(g, a, i, slot, true);
                break;
            case Kind.Food: Nutrition.Eat(g, a, i, source: g.Player); break;
            case Kind.Torch: a.Torch += i.EffectivePower; break;
            default: a.Bag.Add(i); break;
        }
        return true;
    }
}

public static partial class Sim
{
    sealed partial class Neighborhood
    {
        readonly List<Sharing.Store> stores;
        bool VisitStorage(Actor a)
        {
            if (stores.Count == 0 || a.Hostile || !a.Companion && a.SiteId == 0) return false;
            foreach (var source in stores)
            {
                int distance = a.Distance(source.X, source.Y, source.Z);
                if (distance > (a.Companion ? 5 : 14) || Sharing.Choose(g, a, source) is not { } item) continue;
                if (distance <= 1) return Sharing.Take(g, a, source, item);
                // Remain available at public counters and don't pull a party
                // member away from a fight or across a blocked passage.
                if (a.Alert > 0 || a.Role == Role.Merchant && !a.Companion ||
                    a.Companion && p.Distance(source.X, source.Y, source.Z) > 5 ||
                    !Clear(g, a.X, a.Y, source.X, source.Y, source.Z)) continue;
                var before = (a.X, a.Y);
                Approach(a, source.X, source.Y);
                if (before != (a.X, a.Y)) return true;
            }
            return false;
        }
    }
}
