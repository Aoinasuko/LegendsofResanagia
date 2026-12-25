namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckWalk(Store source)
    {
        const int x = 50_009, y = 50_009;
        Adventure Session()
        {
            var s = new Adventure(source) { g = source.Load(), page = Page.Play };
            var world = s.g;
            world.WildWorld = false;
            (s.P.X, s.P.Y, s.P.Z, s.P.Speed) = (x, y, 0, 83);
            world.Actors.RemoveAll(n => s.P.Distance(n) < 60);
            for (int j = -3; j <= 22; j++)
                for (int i = -3; i <= 22; i++)
                {
                    long index = Game.Index(x + i, y + j, 0);
                    world.Surface[index] = new() { Terrain = Terrain.Ground, Seen = true };
                    world.Regrows[index] = world.Turn + Farming.Day;
                }
            return s;
        }

        var a = Session();
        var g = a.g;
        var p = a.P;
        void Check(bool test, string detail)
        {
            if (!test) throw new InvalidOperationException($"自動歩行 / {detail}  {g.Messages.LastOrDefault()}");
        }
        void Finish()
        {
            for (int i = 0; i <= RunLimit && a.Walking; i++) a.StepRoute();
            Check(!a.Walking, "終了しない");
        }
        void Halt(string reason)
        {
            var before = (p.X, p.Y, p.Z, g.Turn, g.PendingTime);
            Check(a.Walking, "停止判定前の経路がない");
            a.StepRoute();
            Check(!a.Walking && before == (p.X, p.Y, p.Z, g.Turn, g.PendingTime) &&
                g.Messages[^1].Contains(reason) && g.Messages[^1].Contains(Game.LevelName(p.Z)) &&
                !g.Messages[^1].Contains(p.X.ToString()) && !g.Messages[^1].Contains(p.Y.ToString()), reason);
        }

        var manual = Session();
        a.Key(Keys.Right, true);
        Finish();
        for (int i = 0; i < 20; i++) manual.Key(Keys.Right);
        Check(p.Distance(x + 20, y) == 0 && g.Messages[^1].Contains("出発点から東 20歩") &&
            (g.Turn, g.PendingTime, g.State, p.Hunger) ==
            (manual.g.Turn, manual.g.PendingTime, manual.g.State, manual.P.Hunger) &&
            g.Actors.Select(n => (n.X, n.Y, n.Z, n.ActionCredit)).SequenceEqual(
                manual.g.Actors.Select(n => (n.X, n.Y, n.Z, n.ActionCredit))), "通常の20歩と同じ時間・行動");
        p.X = x;
        p.Speed = 100;
        a.Key(Keys.NumPad3, true);
        a.StepRoute();
        long turn = g.Turn;
        a.Key(Keys.Space);
        Check(p.Distance(x + 1, y + 1) == 0 && !a.Walking && g.Turn == turn && a.page == Page.Play,
            "斜め連続歩行を止めたキーで待機しない");
        (p.X, p.Y) = (x, y);
        a.Key(Keys.Right, true);
        a.Key(Keys.Escape);
        Check(!a.Walking && a.page == Page.Pause, "停止して一時停止");
        a.Key(Keys.Escape);
        a.Key(Keys.Right, true);
        a.StopWalking("フォーカス喪失");
        a.StepRoute();
        Check(!a.Walking && g.Turn == turn && g.Messages[^1].Contains("フォーカス喪失"), "復帰しても再開しない");

        for (int i = 0; i <= 6; i++) g.At(x + i, y).Terrain = Terrain.Road;
        g.At(x + 3, y - 1).Terrain = Terrain.Road;
        a.Key(Keys.Right, true);
        Finish();
        Check(p.X == x + 2 && g.Messages[^1].Contains("分岐"), "分岐の手前");
        a.Key(Keys.M);
        for (int i = 0; i < 4; i++) a.Key(Keys.Right, true);
        Check(!a.Walking && a.lookX == x + 6, "地図上のShiftは縮尺の微調整");
        a.Key(Keys.U);
        Finish();
        Check(p.X == x + 6 && g.MarkX == p.X && !g.MarkName.Contains(p.X.ToString()) &&
            !g.MarkName.Contains(p.Y.ToString()), "座標を表示せずに目印まで分岐を通過");
        p.X = x;
        for (int i = 0; i <= 6; i++) g.At(x + i, y).Terrain = Terrain.Ground;
        g.At(x + 3, y - 1).Terrain = Terrain.Ground;
        for (int i = 0; i <= 5; i++)
        {
            g.At(x + i, y + 1).Terrain = Terrain.Wall;
            if (i != 3) g.At(x + i, y - 1).Terrain = Terrain.Wall;
        }
        a.Key(Keys.Right, true);
        Finish();
        Check(p.X == x + 2 && g.Messages[^1].Contains("分岐"), "通路の三叉路");
        p.X = x;
        for (int i = 0; i <= 5; i++)
            g.At(x + i, y + 1).Terrain = g.At(x + i, y - 1).Terrain = Terrain.Ground;
        g.Minute = 30;
        p.Torch = 0;
        g.At(x + 5, y).Seen = false;
        a.Key(Keys.Right, true);
        Finish();
        Check(p.X == x + 4 && g.Messages[^1].Contains("見えていなかった"), "開始時の視界外で未探索のマス");
        g.Minute = 600;
        p.X = x;

        var step = g.At(x + 1, y);
        step.Terrain = Terrain.Bridge;
        a.Key(Keys.U);
        step.Terrain = Terrain.Water;
        step.Depth = 4;
        Halt("水中");
        step.Depth = 0;
        step.Terrain = Terrain.Ground;
        var visitor = new Actor { Id = g.Id(), X = x + 1, Y = y, Role = Role.Resident };
        a.Key(Keys.U);
        g.Actors.Add(visitor);
        Halt("生き物");
        visitor.X = x + 12;
        visitor.Hostile = true;
        a.Key(Keys.U);
        visitor.X = x + 7;
        Halt("敵");
        g.Actors.Remove(visitor);

        a.Key(Keys.Right, true);
        step.Height = -5;
        Halt("落差");
        step.Height = 0;
        step.Terrain = Terrain.Chasm;
        a.Key(Keys.Right, true);
        Halt("落下");
        step.Terrain = Terrain.Lava;
        a.Key(Keys.Right, true);
        Halt("溶岩");
        step.Terrain = Terrain.Water;
        step.Flood = new(Terrain.Floor, null);
        a.Key(Keys.Right, true);
        Halt("浸水");
        step.Flood = null;
        step.Terrain = Terrain.Ground;

        long k = Game.Index(x + 1, y, 0);
        a.Key(Keys.U);
        g.Plots[k] = new(x + 1, y, g.Plants.First(f => f.Touch > 0).Id, 0, g.Turn, 1, 1, false, false);
        Halt("植物");
        g.Plots.Remove(k);
        a.Key(Keys.U);
        g.Clouds.Add(new() { Effect = "神経毒の霧", X = x + 1, Y = y, Start = g.Turn, End = g.Turn + 3 });
        Halt("甘い霧");
        g.Clouds.Clear();
        a.Key(Keys.U);
        g.Fields.Add(new()
        {
            Formula = new("trap", "罠", 1, 0, "", "", [new(Essence.Poison, 1, 100)], "", true, true, 1, 1, 0, Shape.罠),
            X = x + 1,
            Y = y,
            Armed = true,
            Hostile = true,
            End = g.Turn + 2
        });
        Halt("罠");
        g.Fields[0] = new()
        {
            Formula = new("vial", "薬液", 1, 0, "", "", [new(Essence.Poison, 1, 100)], "", false, true, 0, 1, 0),
            X = x + 1,
            Y = y,
            End = g.Turn + 2
        };
        a.Key(Keys.Right, true);
        Halt("薬液");
        g.Fields.Clear();

        step.Terrain = Terrain.Stairs;
        step.Down = true;
        var sample = new Item { Id = g.Id(), Kind = Kind.Food, X = x + 1, Y = y };
        g.Ground.Add(sample);
        a.Key(Keys.Right, true);
        a.StepRoute();
        Check(p.Distance(x + 1, y, 0) == 0 && g.Ground.Contains(sample), "階段を使わず拾わない");
        a.StopWalking("入力中断");
        p.X = x;
        step.Terrain = Terrain.Ground;
        step.Down = false;
        g.Ground.Remove(sample);

        var owner = g.Actors.First(n => Markets.Fixed(n) && n.Facility == Facility.Smith && n.Shop!.Z == 0);
        var unpaid = new Item { Id = g.Id(), ShopId = owner.Id };
        p.Bag.Add(unpaid);
        a.Here.SiteId = step.SiteId = owner.SiteId;
        a.Here.Facility = step.Facility = owner.Facility;
        a.Key(Keys.Right, true);
        a.StepRoute();
        Check(p.X == x + 1 && Markets.Unpaid(unpaid), "店内は移動できる");
        Halt("未払い");
        Check(!unpaid.Stolen && Markets.Unpaid(unpaid) && !owner.Hostile, "退店せず未払いのまま止まる");
        p.Bag.Remove(unpaid);
        p.Hunger = 15;
        a.Key(Keys.Right, true);
        Halt("空腹");
        p.Hunger = 90;
        a.Key(Keys.Right, true);
        p.Paralysis = 2;
        Halt("動かせない");
        p.Paralysis = 0;
        a.Key(Keys.Right, true);
        p.Z = -1;
        Halt("階");
        p.Z = 0;
        p.Poison = 1;
        a.Key(Keys.Right, true);
        a.StepRoute();
        Check(!a.Walking && p.X == x + 2 && g.Messages[^1].Contains("負傷"), "被弾した時点で止まる");
    }
}
