using System.Drawing.Imaging;

namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckCreatureLore(Store source, string folder, bool preview)
    {
        var temp = new Store(Path.Combine(Path.GetTempPath(), $"lor-lore-{Guid.NewGuid():N}.lor"));
        var g = source.Load();
        var game = new Adventure(temp) { g = g, page = Page.Play, active = true };
        var p = g.Player;
        void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException($"生物の知識 / {reason}  {game.page} {game.title}");
        }
        void Press(params Keys[] keys) { foreach (var key in keys) game.Key(key); }
        void Focus(string term)
        {
            int index = game.rows.FindIndex(r => r.Name.Contains(term));
            Check(index >= 0, term);
            Press(Keys.Home);
            for (int i = 0; i < index; i++) Press(Keys.Down);
        }
        void Frame(string name)
        {
            if (!preview) return;
            var grid = new Grid();
            game.Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
        }

        try
        {
            var broker = g.Actors.First(a => a.Informant && a.SiteId == g.Sites[0].Id);
            g.CreatureRecords.Clear();
            int x = p.X += 48, y = p.Y += 48;
            for (int dx = -5; dx <= 5; dx++)
                for (int dy = -5; dy <= 5; dy++)
                    g.Surface[Game.Index(x + dx, y + dy, 0)] = new Tile { Terrain = Terrain.Floor };
            (broker.X, broker.Y, broker.Sleep, broker.Level) = (x - 1, y + 1, 0, 7);
            Actor Add(string name, int dx, int dy, int level = 17)
            {
                var a = new Actor
                {
                    Id = g.Id(),
                    X = x + dx,
                    Y = y + dy,
                    Name = name,
                    Role = Role.Monster,
                    Level = level,
                    Glyph = 'd',
                    Species = "霜狼",
                    Diet = Diet.Carnivore,
                    Skills = ["凍傷の息"],
                    Innate = new() { ["氷結"] = 5, ["火炎"] = -3 },
                    Hp = [90, 120, 50, 50, 75, 75],
                    MaxHp = [90, 120, 50, 50, 75, 75]
                };
                g.Actors.Add(a);
                return a;
            }
            var wolf = Add("冬牙", 0, 1);
            var twin = Add("冬牙", -1, 0);
            var distant = Add("銀嶺", 2, 0);
            var stronger = Add("吹雪", -2, 0, 18);
            var below = Add("岩陰", 1, 1);
            below.Z = -1;
            var def = ItemDefinitions.All["sword"];
            wolf.Weapon = def.Create(g, def.Materials[0]);
            wolf.Weapon.Affixes = [new(AffixKind.Stat, "筋力", 8), new(AffixKind.Stat, "耐久", 2)];
            Stats.Refresh(wolf);
            g.Pin(x + 1, y).Terrain = Terrain.Wall;
            CreatureLore.ObserveVisible(g);
            Check(g.CreatureRecords.ContainsKey(wolf.Id) && !g.CreatureRecords.ContainsKey(below.Id) &&
                !g.CreatureRecords.ContainsKey(distant.Id), "壁越しや別の階は未発見");
            string text = game.Profile(wolf);
            Check(text.Contains("不明") && !text.Contains("凍傷の息") && !text.Contains("Lv ") && !text.Contains("全体HP") &&
                !text.Contains("筋力") && !text.Contains("肉食") && CreatureLore.Certain(g, p), "未知の個体と自分の表示");
            p.Gold = 500;
            Check(!Society.BuyCreatureLore(g, broker, distant) && !Society.BuyCreatureLore(g, broker, below) &&
                !Society.BuyCreatureLore(g, broker, stronger) && p.Gold == 500, "未発見と上限より1高い相手は購入不可");
            Check(Sim.Attack(g, wolf) && Sim.Magic(g, wolf, 2), "近接と魔法の交戦");
            text = game.Profile(wolf);
            Check(text.Contains("曖昧") && text.Contains("打撃") && !text.Contains("凍傷の息") &&
                !text.Contains("全体HP") && CreatureLore.Stage(g, twin) == 0, "同ターンは一度、同名同種でも別の記録");
            g.Turn++;
            Sim.ElementHit(g, wolf, p, 3, 1, "物理", "爪");
            text = game.Profile(wolf);
            Check(text.Contains("具体的") && text.Contains("氷結+5") && text.Contains("火炎-3") &&
                text.Contains("凍傷の息") && text.Contains("肉食") && !text.Contains("全体HP") && !text.Contains("筋力"),
                "被弾による耐性・性質・技の開示");
            g.Turn++;
            Check(Sim.Magic(g, wolf, 2), "魔法で調査を完了");
            var hp = wolf.MaxHp.ToArray();
            text = game.Profile(wolf);
            Check(text.Contains("確信的") && text.Contains(Sim.VitalStatus(wolf)) &&
                text.Contains("筋力 18") && text.Contains("筋力 10") && text.Contains("未装備時") &&
                wolf.MaxHp.SequenceEqual(hp) && wolf.Weapon != null, "装備の有無を比較しても実体を変更しない");
            wolf.Hostile = false;
            wolf.Sleep = 10;
            g.Pin(x + 1, y).Terrain = Terrain.Floor;
            Check(Sim.Move(g, 0, -1) && g.CreatureRecords.ContainsKey(distant.Id) && Sim.Move(g, 0, 1),
                "画面を描かずに移動したときの発見");
            distant.X += 30;
            p.Gold = 84;
            Check(CreatureLore.Price(distant) == 85 && !Society.BuyCreatureLore(g, broker, distant) &&
                p.Gold == 84 && CreatureLore.Stage(g, distant) == 0, "価格と残高の検査");
            p.Gold = 85;
            int income = broker.Gold;
            game.Meet(broker);
            Focus("生物の調査");
            Press(Keys.Enter);
            Focus("銀嶺");
            Check(game.rows.Any(r => r.Name.Contains("吹雪") && r.Choose == null) &&
                game.rows.All(r => !r.Name.Contains("岩陰")), "上限を超す相手と未発見の区別");
            Frame("CreatureBroker");
            Press(Keys.Enter, Keys.Enter);
            Check(p.Gold == 85 && game.rows[game.cursor].Name.Contains("銀嶺"), "既定はキャンセル");
            Press(Keys.Enter, Keys.Down, Keys.Enter);
            Check(p.Gold == 0 && broker.Gold == income + 85 && CreatureLore.Certain(g, distant) &&
                game.title.Contains("生物") && game.rows[game.cursor].Text.Contains("全体HP"), "視界外でも上限ちょうどなら調査可能");
            p.Gold = 500;
            Check(!Society.BuyCreatureLore(g, broker, distant) && p.Gold == 500, "再購入できない");
            Press(Keys.Escape, Keys.J, Keys.Shift | Keys.Tab);
            Focus("[確信的]  " + game.SightingName(wolf));
            Frame("CreatureLore");
            Press(Keys.Tab);
            Check(game.title.Contains("追跡中"), "生物から先頭の情報タブへ");
            twin.Dead = true;
            p.Dead = true;
            Society.OnDeath(g, p);
            game.page = Page.Dead;
            Press(Keys.Enter);
            Check(g.AwaitingHeir && temp.Exists, "世代交代の保存");
            game = new Adventure(temp);
            Press(Keys.Enter, Keys.Shift | Keys.Enter);
            Check(game.page == Page.Play && game.P.Id != p.Id && game.g.Generation == g.Generation, "別の旅人で再開");
            var next = temp.Load();
            Check(next.CreatureRecords[wolf.Id].Stage == 3 && next.CreatureRecords[distant.Id].Stage == 3 &&
                next.CreatureRecords[twin.Id].Stage == 0 && next.CreatureRecords[wolf.Id].Number != next.CreatureRecords[twin.Id].Number,
                "交戦と購入の情報が発見済みの個体ごとに継承される");
        }
        finally
        {
            File.Delete(temp.FilePath);
            File.Delete(temp.FilePath + ".bak");
        }
    }
}
