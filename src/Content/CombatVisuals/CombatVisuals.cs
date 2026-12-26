using System.Globalization;

namespace Resanagia;

public partial class Game
{
    // Only the interactive client requests frames. No render state is serialized.
    internal Queue<FxFrame>? Frames;
}

internal readonly record struct FxMark(int X, int Y, char Glyph);
internal sealed record FxFrame(int Z, int Tint, FxMark[] Marks);

internal static class CombatVisuals
{
    enum Motion { Bolt, Ray, Burst }
    static readonly Dictionary<string, (Motion Mode, int Color)> styles = [];
    internal static int StepMs { get; private set; } = 40;

    internal static void Load()
    {
        var root = XmlData.Root("CombatVisuals.xml", "CombatVisuals");
        root.Only("stepMs");
        StepMs = root.Number("stepMs", 15, 150);
        styles.Clear();
        foreach (var e in root.Elements())
        {
            e.Only("id", "mode", "color");
            string rgb = e.Required("color");
            if (e.Name != "Style" || e.HasElements || rgb.Length != 6 ||
                !int.TryParse(rgb, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int color) ||
                !styles.TryAdd(e.Required("id"), (e.Choice<Motion>("mode"), color)))
                throw e.Error("演出の定義・色・ID を確認してください。");
        }
        foreach (var id in new[] { "arrow", "spell", "breath" })
            if (!styles.ContainsKey(id)) throw root.Error($"演出 {id} が必要です。");
    }

    static void Push(Game g, int z, int tint, IEnumerable<FxMark> marks, int hold = 1)
    {
        if (g.Frames == null || z != g.Player.Z || g.Frames.Count >= 48) return;
        var visible = marks.Where(m => Sim.CanSee(g, m.X, m.Y, z)).ToArray();
        if (visible.Length == 0) return;
        var frame = new FxFrame(z, tint, visible);
        while (hold-- > 0 && g.Frames.Count < 48) g.Frames.Enqueue(frame);
    }

    internal static void Flight(Game g, Actor a, IEnumerable<(int X, int Y)> path, bool ray, int color)
    {
        var marks = new List<FxMark>();
        int x = a.X, y = a.Y;
        foreach (var p in path)
        {
            if (g.Frames is not { Count: < 48 }) break;
            var tip = new FxMark(p.X, p.Y, '*');
            Push(g, a.Z, color, marks.Append(tip));
            if (ray)
            {
                char segment = x == p.X ? '|' : y == p.Y ? '-' :
                    Math.Sign(p.X - x) == Math.Sign(p.Y - y) ? '\\' : '/';
                marks.Add(tip with { Glyph = segment });
            }
            x = p.X; y = p.Y;
        }
        if (ray && marks.Count > 1)
            Push(g, a.Z, color, marks.SkipLast(1).Append(marks[^1] with { Glyph = '*' }), 2);
    }

    internal static void Burst(Game g, int z, IEnumerable<(int X, int Y)> cells, int color)
    {
        if (g.Frames == null) return;
        var marks = cells.Select(c => new FxMark(c.X, c.Y, '*')).ToArray();
        Push(g, z, color, marks, 3);
        Push(g, z, Ink.Mix(Ink.Void, color, .54), marks, 2);
    }

    internal static void Spell(Game g, Actor source, Actor target, string id)
    {
        if (g.Frames == null || g.Player.Z != source.Z || source.Z != target.Z) return;
        var (mode, color) = styles.GetValueOrDefault(id, styles["spell"]);
        var path = Sim.Line(source.X, source.Y, target.X, target.Y);
        if (source == target) Burst(g, source.Z, [(source.X, source.Y)], color);
        else if (mode == Motion.Burst) Burst(g, source.Z, path, color);
        else Flight(g, source, path, mode == Motion.Ray, color);
    }

    internal static void Breath(Game g, int z, IEnumerable<(int X, int Y)> cells) =>
        Burst(g, z, cells, styles["breath"].Color);

    internal static void Impact(Game g, Actor center, string id, Func<int, int, bool> contains)
    {
        if (g.Frames == null || center.Z != g.Player.Z || center.Distance(g.Player) > 21) return;
        var cells = from x in Enumerable.Range(center.X - 1, 3)
                    from y in Enumerable.Range(center.Y - 1, 3)
                    where g.Inside(x, y, center.Z) && contains(x, y)
                    select (x, y);
        Burst(g, center.Z, cells, styles.GetValueOrDefault(id, styles["spell"]).Color);
    }

    internal static void Cast(Game g, Actor caster, Formula f, Arcana.Aim aim)
    {
        if (g.Frames == null || caster.Z != g.Player.Z) return;
        int color = styles.GetValueOrDefault(SharedEffects.Of(f.Effects[0].Effect).Element, styles["spell"]).Color;
        if (aim.Path.Count > 0) Flight(g, caster, aim.Path, f.Form == Shape.光線, color);
        else if (f.Form == Shape.通常 && f.Offensive)
            Flight(g, caster, Sim.Line(caster.X, caster.Y, aim.X, aim.Y), false, color);
        if (aim.Path.Count == 0 && !(f.Form == Shape.通常 && f.Offensive) || f.Radius > 0)
            Burst(g, caster.Z, aim.Cells.Where(p => Math.Max(Math.Abs(p.Item1 - aim.X), Math.Abs(p.Item2 - aim.Y)) <= f.Radius), color);
    }
}

internal sealed partial class Adventure
{
    int frameTop;
    internal void BeginVisuals()
    {
        if (g == null) return;
        if (!active) g.Frames = null;
        else if (page != Page.Play) SkipFrames();
        else g.Frames ??= new();
    }
    internal bool Animating => g?.Frames?.Count > 0;
    internal void SkipFrames() => g?.Frames?.Clear();

    internal bool NextFrame(Grid grid)
    {
        while (g?.Frames?.TryDequeue(out var frame) == true)
        {
            if (frame.Z != P.Z) continue;
            bool drew = false;
            foreach (var point in frame.Marks)
            {
                int col = point.X - P.X + 24, row = point.Y - frameTop;
                if (col is < 0 or >= 49 || row is < 0 or >= MapHeight || !Sim.CanSee(g, point.X, point.Y)) continue;
                grid.Put(1 + col * 2, row, point.Glyph, frame.Tint, Ink.Mix(Ink.Void, frame.Tint, .24), 2);
                drew = true;
            }
            if (drew) return true;
        }
        return false;
    }
}

public static partial class ModApi
{
    public static void ShowSpell(Game game, Actor from, Actor to, string style) =>
        CombatVisuals.Spell(game, from, to, style);
    public static void ShowBurst(Game game, int z, IEnumerable<(int X, int Y)> cells, int rgb) =>
        CombatVisuals.Burst(game, z, cells, rgb & 0xffffff);
}
