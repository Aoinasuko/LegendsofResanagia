using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Actor
{
    // A fast actor may save between stepping into lava and advancing the clock.
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    internal long LastLavaTurn;
}

public static partial class Sim
{
    static void LavaContact(Game g, Actor a, Tile tile)
    {
        long turn = g.InWorldTick ? g.Turn : g.Turn + 1;
        if (a.LastLavaTurn == turn) return;
        a.LastLavaTurn = turn;

        const int heat = 20;
        // This pulse uses the wards in force at contact, even if an enchanted
        // garment breaks. Burn carried items before a lethal hit drops them.
        var source = Originator(g, tile.Flood?.Owner);
        int bodyWard = Resistance(a, 1, "火炎");
        int wholeWard = Society.Resistance(a, -1, "火炎");
        using var impact = new ItemGuard.Impact(g);
        foreach (var gear in Society.Equipped(a))
            Wear(g, a, gear, Hazard.Fire, heat, wholeWard: wholeWard);

        int damaged = 0, destroyed = 0;
        void Scorch(List<Item> items)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                // Waterproof or indestructible containers do not shield contents from heat.
                if (item.Contents.Count != 0) Scorch(item.Contents);
                if (ApplyWear(g, a, item, Hazard.Fire, heat, false, wholeWard) == null) continue;
                damaged++;
                if (item.Durability > 0 || item.Kind is Kind.Weapon or Kind.Armor) continue;
                items.RemoveAt(i);
                if (item.Kind == Kind.Arrow && item.Id == a.QuiverId) a.QuiverId = 0;
                destroyed++;
                foreach (var survivor in item.Contents) Society.DropAt(g, a, survivor);
                item.Contents.Clear();
            }
        }

        Scorch(a.Bag);
        if (damaged > 0 && Ally(a))
            g.Log(Loc.T(destroyed == 0 ? "Lava.Items" : "Lava.Destroyed", Who(g, a), damaged, destroyed), LogTone.Danger);
        if (Ally(a) && bodyWard < 20) Afflicted(g, a, "Lava");
        Harm(g, source, a, 1, heat, "溶岩", "火炎", wardAtContact: bodyWard);
    }
}
