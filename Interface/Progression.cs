using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    static string Signed(int value) => value.ToString("+0;-0;±0");
    static string AttributesOf(Func<Stat, int> value) =>
        string.Join("\n", Stats.All.Chunk(3).Select(group =>
            string.Join("   ", group.Select(stat => $"{stat} {value(stat),2}"))));

    Row AttributeRow(Stat stat)
    {
        int natural = Stats.Base(P, stat), xp = Stats.Xp(P, stat);
        int gear = Stats.Equipment(P, stat), mutation = Stats.Mutation(P, stat);
        int actual = Stats.Value(P, stat);
        string label = $"{stat}   {actual,3}   {Signed(actual - natural),4}      経験 {xp,3} / {Stats.Threshold}";
        var (effect, practice) = stat switch
        {
            Stat.筋力 => ($"物理威力 {Signed(Stats.Attack(P))}    近接命中 {Signed(actual - 10)}\n気絶させる確率にも影響する。", "近接攻撃の命中、制圧、武器鍛冶"),
            Stat.耐久 => ($"胴の最大 HP {Signed((actual - 10) * 2)}    他の各部位 {Signed(actual - 10)}\n防御 {Signed(Stats.Defense(P))}    回避 {Signed(actual - 10)}\n水中で息が続く時間にも影響する。", "物理攻撃を受ける、水泳、受け身"),
            Stat.器用 => ($"物理命中・回避 {Signed(2 * (actual - 10))}\n矢に薬を塗る際の威力にも影響する。", "物理攻撃、回避成功、矢に薬を塗る、防具鍛冶、道具製作"),
            Stat.知力 => ($"最大 MP {Signed(actual - 10)}    弓命中 {Signed(actual - 10)}\n攻撃魔法の命中、鑑定の消費、採食量を左右する。", "魔法書、詠唱、新しい証言、弓の命中、調合、採食、製薬"),
            Stat.魔力 => ($"最大 MP {Signed(2 * (actual - 10))}    術の強さ {Signed((actual - 10) / 2)}\n魔法の威力や持続時間に影響する。", "魔法、巻物、渡りの術、製本"),
            _ => ($"交渉による値引き {Talents.Discount(P)}%    調教 {Signed(Talents.Taming(P))}\n好感度の伸びと取引、動物の懐きやすさに影響する。", "会話、贈り物、売買、動物の餌付け")
        };
        var foods = ItemDefinitions.All.Values.Where(d => d.Kind == Kind.Food)
            .SelectMany(d => d.Nutrients.Where(n => n.Stat == stat).Select(n => $"{d.Name}  +{n.Xp}"));
        string bar = new string('#', xp / 5) + new string('.', 20 - xp / 5);
        string text = $"基礎 {natural}   装備 {Signed(gear)}   変異 {Signed(mutation)}\n" +
            $"[{bar}]  あと {Stats.Threshold - xp} 点で基礎 +1\n\n" +
            $"現在の効果\n{effect}\n\n伸ばし方\n{practice}\n\n食事  /  1 食分の経験\n" + string.Join("\n", foods) +
            "\n\n満腹に近いと吸収する栄養も減る。";
        return new(label, text, null, actual > natural ? Moss : actual < natural ? Coral : Paper);
    }

    Row TalentRow(Talent talent)
    {
        var skill = SkillDefinitions.Action(talent);
        int level = skill.Level(P);
        var (action, result) = talent switch
        {
            Talent.格闘 => ("武器を持たずに攻撃する。", $"素手の威力 +{Society.SkillDamage(level)}    命中 +{Society.SkillAccuracy(level)}"),
            Talent.回避 => ("動ける状態で物理攻撃を受ける。", $"技能による回避 +{(level - 1) / 3}    現在の回避 {Sim.Evasion(P)}"),
            Talent.交渉 => ("人と話し、食べ物を贈る。商店や行商人と売買する。", $"会話で友好 +{2 + Talents.Rapport(P)}    贈り物で +{12 + Talents.Rapport(P)}\n通常の金貨取引で {Talents.Discount(P)}% 引き"),
            Talent.調教 => ("[T] 動物に餌を与えて手なずける。", $"懐きやすさ {Signed(Talents.Taming(P))}\n餌 1 個で友好 +{15 + Talents.Taming(P)} ～ +{30 + Talents.Taming(P)}"),
            Talent.採食 => ("[F] 草や木の実を食べる。", $"満腹度の回復量 {Signed(Talents.Harvest(P))}"),
            Talent.調合 => ("[Shift+O] 矢の束に鑑定済みの薬を塗る。", $"塗布する薬の威力 {Signed(Talents.Coating(P))}"),
            Talent.制圧 => ("[P → 捕虜と待遇] 気絶を試みる。", $"気絶の確率補正 {Signed(Talents.Subdue(P))} ポイント\n最終確率は相手の防御、負傷、回避で変わる。"),
            Talent.水泳 => ("水中で潜る、浮上する。", $"息の最大値 {Talents.Breath(P)}    水面で息を補充できる。"),
            Talent.受け身 => ("高所から落下し、衝撃に耐える。", $"身体への落下ダメージを {Talents.Cushion(P)}% 軽減"),
            Talent.農業 => ("[Shift+F] 栽培・採取で種をまき、育った作物を収穫する。", $"生育時間を {(level - 1) / 2}% 短縮\n栽培した株の収穫量 +{(level - 1) / 25}"),
            Talent.伐採 => ("[D] 伐採斧で木を切り倒す。", $"木材の回収量 +{(level - 1) / 15}"),
            Talent.採掘 => ("[D] ショベルで竪穴を掘る。つるはしで岩を掘る。", $"鉱石・宝石・石材の回収量 +{(level - 1) / 20}"),
            Talent.探知 => ("[s] 隠し扉や床・容器の罠を探す。[c] 発見した罠を解除する。", $"器用 {Stats.Value(P, Stat.器用)}    探知と器用が高いほど発見・解除しやすい。"),
            Talent.料理 => ("[Shift+F] 焚火や調理器具で食材を調理する。", $"調理の栄養補正 +{level - 1} ポイント\n焼くだけで元の栄養の {100 + Cooking.Bonus(P, null)}% になる。"),
            Talent.武器鍛冶 or Talent.防具鍛冶 => ($"[Shift+F] {(talent == Talent.武器鍛冶 ? "武器" : "防具")}の製法で鍛える。", ForgeEffect(level)),
            Talent.製薬 => ("[Shift+F] 製法を覚え、材料から薬を作る。", $"薬の威力 +{(level - 1) / 6}。変異の薬を除く。"),
            Talent.道具製作 => ("[Shift+F] 製法を覚え、道具を作る。", $"容器の収納量 +{(level - 1) / 10}    松明の点灯時間 +{3 * (level - 1)} ターン"),
            Talent.製本 => ("[Shift+F] 魔法書や巻物を作る。", $"作った魔法書・巻物の原典は最低 {1 + (level - 1) / 12}。\n習得した原典が強ければそちらを使う。"),
            Talent.読書 => ("[I] や [A] で魔法書を読む。失敗しても経験が入る。", $"知力 {Stats.Value(P, Stat.知力)}    魔力 {Stats.Value(P, Stat.魔力)}\n上達すると読書の成功率と、成功時のストックが増える。"),
            _ => throw new ArgumentOutOfRangeException(nameof(talent))
        };
        return new($"{Column(skill.Name, 12)}Lv {level,2}    {skill.Progress(P)}",
            $"現在の効果  /  能力補正込み\n{result}\n\n伸ばし方\n{action}\n\n{skill.Describe(P)}\n武器ごとの熟練度は [W] → [Tab] で確認。", null, level > 1 ? Gold : Paper);
    }

    static string ForgeEffect(int level)
    {
        var (min, max) = Smithing.Range(level);
        return $"完成品の Lv {min} ～ {max}\nレジェンダリーの確率 {(1 + 2 * (level - 1)) / 10m:0.#}%\n上達すると高い品質が出やすくなる。";
    }

    Row TechniqueRow(SkillDefinition skill)
    {
        int level = skill.Level(P);
        return new($"{Column(skill.Name, 12)}Lv {level,2}    {skill.Progress(P)}",
            $"派生技能    /    {skill.Source!.Name}\nこの技能が 1 レベル上がるたび、{skill.Attribute}の経験 +{skill.Reward}。\n\n" +
            $"「{skill.Source.Name}」を使うと一緒に成長する。\n\n{skill.Describe(P)}", null, level > 1 ? Gold : Paper);
    }

    Row AptitudeRow(SkillDefinition skill)
    {
        if (skill.Kind == SkillKind.Spell && SpellKnowledge.Unknown(P, skill.Id))
            return new($"呪文  {SpellKnowledge.Label(P, skill.Id)}", SpellSummary(skill.Id), null, Sky);
        var ability = skill.For(P);
        string kind = skill.Kind switch
        {
            SkillKind.Weapon => "武器",
            SkillKind.Spell => "呪文",
            SkillKind.Action => "行動",
            _ => "派生"
        };
        string note = skill.Kind == SkillKind.Spell && skill.Id != "渡りの術" && !P.Skills.Contains(skill.Id)
            ? "\n\n未習得。呪文の適性は習得前から巻物にも働く。" : "";
        if (P.Parents?.Blood is { Count: > 1 } blood)
            note += "\n\n受け継いだ適性\n" + string.Join("\n", blood.Select(b =>
                $"{b.Key} {b.Value:P0}   初期 Lv {skill.For(b.Key).Start}   {skill.For(b.Key).Rate}%"));
        return new($"{kind}  {Column(skill.Name, 16)}初期 Lv {ability.Start,2}   {ability.Rate,3}%",
            $"{skill.Describe(P)}\n\n現在 Lv {skill.Level(P)}    {skill.Progress(P)}\n\n" +
            "血統に応じた初期レベルと経験の伸び。訓練などの一時的な効果は含まない。" + note,
            null, ability.Rate > 100 ? Moss : ability.Rate < 100 ? Coral : Paper);
    }

    string ScrollPreview(Item item) => item.Identified && item.Kind == Kind.Scroll && item.Effect != "白紙" &&
        item.WonderId.Length == 0 ? "\n\n使用時の効果\n" + SpellSummary(item.Effect, item.Power) : "";

    decimal TameChance(Actor animal)
    {
        int need = Talents.TameThreshold(animal) - animal.Affinity - Talents.Taming(P);
        return Math.Clamp(31 - need, 0, 16) * 100m / 16;
    }

    bool KnowsSpell(string name) => P.Skills.Contains(name) && !SpellKnowledge.Unknown(P, name);

    string SpellSummary(string name, int? scroll = null)
    {
        if (scroll == null && SpellKnowledge.Unknown(P, name))
            return $"{SpellKnowledge.Label(P, name)}    Lv {Talents.SpellLevel(P, name)}\n" +
                "初めて唱えるまで、名前と効果は分からない。\n[K] で選び、実際に唱えると判明する。";
        int rank = scroll ?? P.SpellRanks.GetValueOrDefault(name, 1);
        if (Discipline.Spell(g, name) is { } spell)
        {
            var study = Arcana.Skill(spell);
            int modifier = Talents.SpellBonus(P, study);
            int strength = Math.Max(1, rank + modifier);
            string outcome = Arcana.Aimed(spell) ? $"命中率 {Talents.SpellChance(P, study)}%    外れても消費する。\n" : "";
            string cost = scroll == null ? "" : "巻物なら消費 MP は 0。\n";
            return $"{name}  Lv {study.Level(P)}    {study.Progress(P)}\n{study.Describe(P)}\n" +
                $"原典 {rank}    技能・魔力・装備 {Signed(modifier)}\n効能補正 +{strength}    補正後の効果を表示\n\n" +
                cost + outcome + Arcana.Summary(g, spell, strength);
        }
        int power = Talents.Power(P, name, rank);
        int level = Talents.SpellLevel(P, name);
        var skill = SkillDefinitions.Spell(name);
        string practice = $"{skill.Name}  Lv {level}    {skill.Progress(P)}\n{skill.Describe(P)}";
        if (name == "渡りの術") return practice + $"\n\n5 分あたり {Talents.TravelRange(P):N0} 歩\n[M] 地図で陸地を選び [G]。到着すると経験を得る。";
        string result = name switch
        {
            "鑑定" => scroll == null ? $"鑑定 1 回 {Talents.Cost(P, name)} MP" : "未鑑定品 1 個の正体を明かす。",
            "灯明" => $"持続 {120 + 15 * power} ターン",
            Wands.ChargeSpell => $"魔法杖を最大 {Wands.Recovery(P, rank)} 回分充填する。",
            "守護" => $"持続 {30 + 5 * power} ターン",
            "治癒" => $"全身 各 {8 + 2 * power}    部位 {(8 + 2 * power) * 2}    傷 {(8 + 2 * power) * 3}",
            _ => $"命中率 {Talents.SpellChance(P, name)}%    威力 {(name == "火矢" ? scroll == null ? 9 + power : 12 + 2 * power : 7 + 2 * power)}\n外れても MP または巻物を消費する。"
        };
        string formula = name == "鑑定" ? "" :
            $"\n原典 {rank}   技能・魔力・装備 {Signed(Talents.SpellBonus(P, name))}   強さ {power}";
        return $"{practice}{formula}\n\n{result}";
    }

    void Abilities(int tab = 0, Action? cancel = null)
    {
        string[] pages = ["六大能力", "行動技能", "呪文熟練", "種族適性"];
        var studies = Discipline.Spells(g).Select(Arcana.Skill);
        var allSkills = SkillDefinitions.All.Concat(studies);
        var spells = allSkills.Where(s => s.Kind == SkillKind.Spell);
        var entries = tab switch
        {
            0 => Stats.All.Select(AttributeRow),
            1 => Enum.GetValues<Talent>().Select(TalentRow).Concat(SkillDefinitions.All
                .Where(s => s.Kind == SkillKind.Technique).Select(TechniqueRow)),
            2 => P.Skills.Concat(spells.Where(s => s.Practiced(P)).Select(s => s.Id)).Append("渡りの術").Distinct().Select(name =>
                new Row($"{(SpellKnowledge.Unknown(P, name) ? SpellKnowledge.Label(P, name) : SkillDefinitions.Spell(P, name).Name)}    Lv {Talents.SpellLevel(P, name)}" +
                    (P.Skills.Contains(name) || name == "渡りの術" ? "    " + StockLabel(name) : "    巻物のみ"),
                    (P.Skills.Contains(name) || name == "渡りの術" ? StockNotes(name) : "") + SpellSummary(name), null,
                    SpellStock.Remaining(P, name) == 0 ? Dim : Sky)),
            _ => allSkills.Where(s => s.Kind != SkillKind.Spell || Guilds.Spells.Contains(s.Id) ||
                    s.Id == "渡りの術" || P.Skills.Contains(s.Id) || s.Practiced(P) || s.For(P) != new Aptitude(1, 100))
                .OrderBy(s => s.For(P).Rate switch { > 100 => 0, < 100 => 1, _ => 2 })
                .ThenByDescending(s => Math.Abs(s.For(P).Rate - 100)).ThenByDescending(s => s.For(P).Start).Select(AptitudeRow)
        };
        int next = (tab + 1) % pages.Length;
        Open($"成長の記録    /    {pages[tab]}    /    {P.Name}", entries, cancel, 0,
            $"[Tab] {pages[next]}へ    [Esc] 戻る", () => Abilities(Cycle(tab + TabStep, pages.Length), cancel));
    }
}
