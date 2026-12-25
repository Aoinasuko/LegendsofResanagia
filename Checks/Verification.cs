using System.Drawing.Imaging;

namespace Resanagia;

internal static class Verification
{
    public static int Run(string[] args)
    {
        string folder = Path.Combine(Environment.CurrentDirectory, "artifacts");
        Directory.CreateDirectory(folder);
        var report = new List<string>();
        try
        {
            int languageIndex = Array.IndexOf(args, "--language");
            XmlData.Load(languageIndex >= 0 ? args.ElementAtOrDefault(languageIndex + 1) ?? throw new ArgumentException("--language") : "Japanese");
            report.AddRange(XmlDefinitions.Conflicts.Select(s => "WARN XML merge: " + s));
            if (args.Contains("--check-mods") || args.Contains("--check"))
            {
                ModHookChecks.Run();
                if (ContentPacks.Ordered.Any(pack => pack is { Id: "Tidewatch", AllowCode: true }))
                {
                    Adventure.CheckTidewatch(args.Contains("--sample-images") ? folder : null);
                    report.Add("PASS Tidewatch selection, loot, targeted actions, skills, custom UI, reward and reload");
                }
                report.Add("PASS mod hooks and definitions");
                if (ContentPacks.Ordered.Count > 1)
                    report.Add("PASS active content packs: " + string.Join(", ", ContentPacks.Ordered.Select(p => p.Id)));
            }
            report.Add($"PASS XML definitions, {ItemDefinitions.All.Count} item bases, {MaterialDefinitions.All.Count} materials");
            if (args.Contains("--check-language"))
            {
                Adventure.CheckLanguage(folder, args.Contains("--preview"));
                report.Add($"PASS {Loc.Language} translation, options, world creation and resume");
                if (!args.Contains("--check")) return 0;
            }
            if ((args.Contains("--validate-data") || args.Contains("--check-mods")) && !args.Contains("--check") && !args.Contains("--preview")) return 0;
            if (args.Contains("--check"))
            {
                ModManagerChecks.Run(args.Contains("--preview") ? folder : null); report.Add("PASS MOD menu, dependency ordering and conflicts");
                FishingChecks.Run(); report.Add("PASS core fishing, water bodies, catches, skills and persistence");
                TargetChecks.Run(); report.Add("PASS off-axis targeting, ranged attacks and NPCs");
                Adventure.CheckJourneyRules(); report.Add("PASS scenario, kits, loot determinism, skill curve, capacity and display");
                CombatExtensionChecks.Run(); report.Add("PASS combat, tactics, traps, spawns, spells and elements");
                WorldExtensionChecks.Run(); report.Add("PASS materials, crafting, flora, anatomy, structures, terrain and flow");
                SocietyExtensionChecks.Run(); report.Add("PASS trade, society, requests, history events and services");
                ExtensionChecks.Run(); report.Add("PASS XML extensions, stocks, tools and combat visuals");
                ContentChecks.Run(); report.Add("PASS pack order, overlays, item names and language fallback");
                HistoryStoryChecks.Run(); report.Add($"PASS history narrative groups, {HistoryStories.Count} parts and event facts");
                TrapChecks.Run(); report.Add("PASS secret doors, floor and container traps, detection, effects and persistence");
                Adventure.CheckTextMenus(); report.Add("PASS text menus, letters, paging, confirmations and epitaph");
                Adventure.CheckSpecialMenus(); report.Add("PASS letter choices in pause, settings, mods, museum and floors");
                ShortcutChecks.Run(); report.Add("PASS field shortcuts, reserved controls and conflicts");
                GlyphChecks.Run(); report.Add("PASS map and object glyphs, XML validation");
                StoreyChecks.Run(); report.Add("PASS open shafts, hand-built stairs, upper floors, demolition, collapse and reload");
                FlowChecks.Run(); report.Add("PASS draining liquids, currents, flooded mines, lava, medicines and reload");
                StabilityChecks.Run(); report.Add("PASS load-bearing pillars, support radius, chain collapse, displacement, damage and reload");
                BridgeChecks.Run(); report.Add("PASS road bridges, crossings, building layers, breakage and reload");
                HeritageChecks.Run(); report.Add("PASS settlement area, furniture origins, placement, commissions and reload");
                Adventure.CheckFieldwork(); report.Add("PASS keypad movement, melee, directional work, duration, interruption and recall");
                SharingChecks.Run(); report.Add("PASS crafted storage permissions, residents, companions, rack exchange and reload");
                TacticsChecks.Run(); report.Add("PASS NPC judgement, item safety, tactics, line of fire and facility signs");
                DeathlessChecks.Run(); report.Add("PASS lethal neck, head-only undead, combat after dismemberment and reload");
                LayerChecks.Run(); report.Add("PASS surface hits, half-damage internal injuries, organ failure and reload");
                HandChecks.Run(); report.Add("PASS arm and hand loss, dropped gear, equipment restrictions and recovery");
                AnatomyChecks.Run(); report.Add("PASS missing parts, blindness, organ failure, regrowth, flight and reload");
                RestorationChecks.Run(); report.Add("PASS church restoration, prostheses, shop stock and saved equipment");
                ButcheryChecks.Run(); report.Add("PASS knife, unconscious target, organs, human and animal meat, sales and crime");
                BestiaryChecks.Run(); report.Add("PASS fixed species, wildlife, speeds, skills, attributes and sex");
                PassiveChecks.Run(); report.Add("PASS innate powers, random gates, reflection, undead healing, combat events and one-shot persistence");
                PerceptionChecks.Run(); report.Add("PASS invisibility, infrared, telepathy, targeting, UI and persistence");
                ExtraEffectChecks.Run(); report.Add("PASS 60 new shared effects, durations, interactions and persistence");
                FieldEffectChecks.Run(); report.Add("PASS effects at birth, fields, delayed echoes, movement and persistence");
                WeaponEffectChecks.Run(); report.Add("PASS shared weapon and arrow effects");
                SharedEffectChecks.Run(); report.Add("PASS shared effect catalog, generation admission, all trigger paths and resistances");
                BodyEffectChecks.Run(); report.Add("PASS 50 body and equipment effects, deadlines and protection");
                ReadingChecks.Run(); report.Add("PASS spellbook durability, reading, failures, surges and skill growth");
                ManaChecks.Run(); report.Add("PASS missing mana, HP cost, fizzle and unconsciousness");
                WandChecks.Run(); report.Add("PASS random wands, components, targeting, charges, recharging and reload");
                VitalityChecks.Run(); report.Add("PASS global HP, loss of consciousness, recovery, exemptions and reload");
                PersonalityChecks.Run(); report.Add("PASS personality axes, compatibility, NPC relationships and XML extension");
                DefinitionChecks.Run(); report.Add("PASS custom biome, wildlife, XML structure scripts, level bounds and validation");
                JusticeChecks.Run(); report.Add("PASS survivors, travel, local alerts, restricted trade and royal pursuit");
                InformantChecks.Run(); report.Add("PASS unidentified stock, appraisal, rumors, practical knowledge and reload");
                ConstructionChecks.Run(); report.Add("PASS building materials, beds, wall torches, armor racks and magical furniture");
                MiningChecks.Run(); report.Add("PASS mining, logging, geology, tools and refining");
                ErrandChecks.Run(); report.Add("PASS bulletin boards, accepted errands, deadlines, delivery and goodwill");
                FloraChecks.Run(); report.Add("PASS fixed and world-specific flora, food, cooking and exposures");
                FarmingChecks.Run(); report.Add("PASS cultivation, harvesting, competition, spread and succession");
                AlchemyChecks.Run(); report.Add("PASS research, brewing, reaction triggers, liquid contact, dwell and reload");
                ArcanaChecks.Run(); report.Add("PASS historical spells, spell schools, casting, guild orders and binding");
                SkillChecks.Run(); report.Add("PASS XML skills, aptitudes and inheritance");
                ItemLevelChecks.Run(); report.Add("PASS item levels, NPC equipment and Resanagia Lv 50");
                ProgressionChecks.Run(); report.Add("PASS attribute growth, spell accuracy, proficiency and action effects");
                StatEffectChecks.Run(); report.Add("PASS attribute affixes and mutations");
                ContestChecks.Run(); report.Add("PASS physical checks, unarmed combat, dodge and archery");
                WorkshopChecks.Run(); report.Add("PASS smithing, pharmacy, tools and binding by instruction or magic");
                CookingChecks.Run(); report.Add("PASS food varieties, recipes, cooking, corpses and poisoning");
                NutritionChecks.Run(); report.Add("PASS food and nutrient experience");
                FamilyChecks.Run(); report.Add("PASS kinship, marriage, inheritance, childbirth and dynasties");
                RoadChecks.Run(); report.Add("PASS roads, trade routes, bandit hideouts and loot");
                GuildChecks.Run(); report.Add("PASS guild training, orders, sales and recruitment");
                FieldChecks.Run(); report.Add("PASS quivers, coatings, containment and rebellion");
                MarketChecks.Run(); report.Add("PASS shelves, checkout, theft, replenishment");
                CreatureChecks.Run(); report.Add("PASS XML creatures and anatomy");
                ElementChecks.Run(); report.Add("PASS elemental effects, mutations and wounds");
                EquipmentChecks.Run(); report.Add("PASS slots, skills and enchantments");
                InventoryChecks.Run(); report.Add("PASS containers, load and unique effects");
                TimeChecks.Run(); report.Add("PASS speed, metabolic clock and overload");
                TechnologyChecks.Run(); report.Add("PASS regional invention, trade and production");
                MaterialChecks.Run(); report.Add("PASS material properties and durability");
                ItemChecks.Run(); report.Add("PASS XML item production, equipment modifiers, names and supplies");
                RelicChecks.Run(); report.Add("PASS historical relics");
            }
            Adventure.Rehearsal(folder, args.Contains("--preview"), report);
            if (args.Contains("--check"))
            {
                report.Add("PASS " + Adventure.CheckJourney(folder, args.Contains("--preview")));
                WorldChecks.Run(100); report.Add("PASS 100 worlds, 1300 relic histories, 100000 x 100000 tiles, islands, bridges, river depths, settlements, history and floor connectivity");
                SocietyChecks.Run(); report.Add("PASS people, knowledge, commerce and equipment");
                WaterChecks.Run(); report.Add("PASS swimming, drowning, raft and underwater saves");
                SimChecks.Run(); report.Add("PASS two-floor pursuit in both directions, offscreen AI, metabolism, combat and survival");
            }
            report.Add("PASS");
            return 0;
        }
        catch (Exception e) { report.Add(e.ToString()); return 1; }
        finally { File.WriteAllLines(Path.Combine(folder, "report.txt"), report); }
    }
}

internal sealed partial class Adventure
{
    internal static void Rehearsal(string folder, bool preview, List<string> report)
    {
        string temp = Path.Combine(Path.GetTempPath(), "resanagia-" + Guid.NewGuid().ToString("N") + ".lor");
        var file = new Store(temp);
        using var display = new Display(10);
        var canvas = new Grid();
        Adventure a = new(file);
        void Check(bool value, string msg) { if (!value) throw new InvalidOperationException(msg); }
        void Frame(string name)
        {
            a.Draw(canvas);
            if (!preview) return;
            display.Render(canvas);
            display.Image.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
        }
        void KeysIn(params Keys[] command) { foreach (var key in command) a.Key(key); }
        try
        {
            Frame("Title"); KeysIn(Keys.N);
            a.CommitText("セリア"); a.options[8][0] = "20261224";
            Frame("Create"); KeysIn(Keys.Shift | Keys.Enter);
            var original = a.g;
            Check(original.Year == 501 && a.page == Page.Play && file.Exists, "new journey");
            Frame("Field");
            if (preview) CheckVisuals(file, folder);
            CheckAnatomyUi(file, folder, preview); report.Add("PASS anatomy list, triage, sidebar and healing targets");
            CheckHud(file, folder, preview); report.Add("PASS field sidebar, nearby life and core HP, visibility and inspection");
            CheckControls(file, folder, preview); report.Add("PASS action search, favorites, inspection, nine-line HUD and scrolling log");
            CheckSearchControls(file, folder, preview); report.Add("PASS search, inspect, disarm, guarded opening, health and precise wait controls");
            CheckCreatureLore(file, folder, preview); report.Add("PASS individual creature knowledge, stages, informants, inheritance and costs");
            CheckAtlas(file); report.Add("PASS charted terrain, unknown map, guides and hereditary travel records");
            CheckWalk(file); report.Add("PASS directional running and interrupted route safety");
            CheckSpellStocks(file, folder, preview); report.Add("PASS spell stock, empty spell selection, refill, silence, blessings and reload");
            CheckItemKnowledge(file, folder, preview); report.Add("PASS first use, names, unidentified spells, confirmation, equipment and persistence");
            CheckUse(file); report.Add("PASS use, pickup, signs, tools and selection");
            CheckDanger(file); report.Add("PASS danger confirmations and cancellation");
            CheckPause(file, folder, preview);
            report.Add("PASS pause, help, options tabs, shortcut capture, failed saves and resume");
            KeysIn(Keys.N);
            Check(a.rows.Count == 6 && a.rows[0].Name.Contains("筋力") && a.rows[0].Text.Contains("基礎"), "成長画面");
            Frame("Attributes");
            KeysIn(Keys.Tab, Keys.Down, Keys.Down);
            Check(a.rows[a.cursor].Name.Contains("交渉"), "行動技能一覧");
            Frame("Talents");
            KeysIn(Keys.Tab);
            Check(a.rows.Any(r => r.Name.Contains("渡りの術")), "呪文ごとの熟練度");
            KeysIn(Keys.Tab);
            Check(a.rows.Any(r => r.Name.Contains("初期 Lv")), "種族適性");
            Frame("Aptitudes");
            KeysIn(Keys.Escape);
            // Use an isolated session to inspect casting without changing the saved journey.
            var savedSession = a;
            a = new Adventure(file);
            KeysIn(Keys.Enter);
            foreach (string spell in new[] { "火矢", "治癒", "灯明", "鑑定", "守護", "腐炎" })
            {
                var book = Spellcraft.Make(a.g, spell, Kind.Book, 2);
                a.P.Bag.Add(book);
                Check(Society.Use(a.g, book), "魔法の習得");
            }
            a.P.SpellUses["火矢"] = 24;
            KeysIn(Keys.K);
            Check(a.rows[0].Name.Contains("Lv 5") && a.rows[0].Text.Contains("命中率"), "魔法の技能と威力");
            Frame("SpellSkills");
            KeysIn(Keys.Escape);
            a = savedSession;
            new Adventure(file).CheckStoreys(folder, preview);
            new Adventure(file).CheckStability(folder, preview);
            new Adventure(file).CheckBridge(folder, preview);
            new Adventure(file).CheckHeritage(folder, preview);
            new Adventure(file).CheckSharing(folder, preview);
            new Adventure(file).CheckWands(folder, preview);
            new Adventure(file).CheckPersonality(folder, preview);
            new Adventure(file).CheckGuildScreens(folder, preview);
            new Adventure(file).CheckFieldTools(folder, preview);
            new Adventure(file).CheckNutrition(folder, preview);
            new Adventure(file).CheckCooking(folder, preview);
            new Adventure(file).CheckErrands(folder, preview);
            new Adventure(file).CheckMining(folder, preview);
            new Adventure(file).CheckConstruction(folder, preview);
            new Adventure(file).CheckInformant(folder, preview);
            new Adventure(file).CheckFarming(folder, preview);
            new Adventure(file).CheckArcana(folder, preview);
            new Adventure(file).CheckResearch(folder, preview);
            new Adventure(file).CheckCrafting(folder, preview);
            report.Add("PASS keyboard cooking, smithing, pharmacy, tools, binding, lesson persistence");
            new Adventure(file).CheckHeir(folder, preview);
            report.Add("PASS child succession, persistent identity and reload");
            new Adventure(file).CheckRelicView(folder, preview);
            report.Add("PASS relic history and museum registration, duplicate, title, deletion");
            a = new Adventure(file);
            KeysIn(Keys.Enter);
            var hero = a.P;
            var healing = hero.Bag.Single(i => i.Kind == Kind.Potion);
            hero.Wounds.Add(new() { Slot = 2, Loss = 6, Name = "切傷", Source = "短剣" });
            hero.Wounds.Add(new() { Slot = 2, Loss = 5, Name = "凍傷", Source = "凍傷の息" });
            hero.Hp[2] -= 11;
            hero.VitalLoss += 11;
            KeysIn(Keys.H, Keys.Down); Frame("Wounds"); KeysIn(Keys.Escape, Keys.I);
            int position = a.rows.FindIndex(r => r.Name.Contains(healing.Name));
            Check(position >= 0, "治癒薬の選択");
            for (int j = 0; j < position; j++) a.Key(Keys.Down);
            KeysIn(Keys.Enter, Keys.Enter, Keys.Down); Frame("Healing");
            KeysIn(Keys.Enter, Keys.Escape);
            Check(hero.Bag.Contains(healing) && a.g.Turn == 0 && hero.Wounds.Count == 2, "部位の治療を取り消す");
            KeysIn(Keys.End, Keys.Enter, Keys.End, Keys.Enter);
            Check(a.page == Page.Play && hero.Hp[2] == hero.MaxHp[2] - 6 && hero.Wounds.Single().Bleeding &&
                !hero.Bag.Contains(healing), "凍傷だけを治す");
            var box = ItemDefinitions.Supply(a.g, "dryBag");
            hero.Bag.Add(box);
            KeysIn(Keys.I, Keys.End, Keys.Enter, Keys.Enter, Keys.Tab);
            Frame("Storage");
            KeysIn(Keys.Enter);
            Check(a.page == Page.Play && box.Contents.Count == 1 && !hero.Bag.Contains(box.Contents[0]), "鞄に収納");
            var stored = box.Contents[0];
            KeysIn(Keys.I, Keys.End, Keys.Enter, Keys.Enter, Keys.Enter);
            Check(box.Contents.Count == 0 && hero.Bag.Contains(stored), "鞄から取り出す");
            report.Add("PASS keyboard healing, cancellation and storage");
            a = new Adventure(file);
            KeysIn(Keys.Enter);
            CheckFloors(file, folder, preview, report);
            report.Add($"world {original.Name} year {original.Year} actors {original.Actors.Count} sites {original.Sites.Count} events {original.History.Count}");
            int px = a.P.X, py = a.P.Y;
            KeysIn(Keys.M); Frame("Atlas");
            KeysIn(Keys.Right, Keys.Down);
            Check(a.lookX == px + 100 && a.lookY == py + 100, "地図の縮尺");
            a.Key(Keys.Left, true);
            Check(a.lookX == px + 99, "地図の微調整");
            KeysIn(Keys.Home, Keys.Space); Frame("Overview");
            Check(a.overview && a.lookX == px && a.lookY == py, "全域図");
            KeysIn(Keys.Escape, Keys.I); Frame("Inventory");
            KeysIn(Keys.Escape, Keys.Shift | Keys.H); Frame("History"); KeysIn(Keys.Tab, Keys.Tab, Keys.Tab, Keys.Tab);
            Check(a.title.EndsWith("技術の系譜") && a.rows.Count == a.g.Discoveries.Count, "技術の系譜");
            Frame("Technology"); KeysIn(Keys.Enter);
            Check(a.rows.Count == a.g.Discoveries[^1].Stage + 1, "原型まで遡る");
            Frame("Pedigree"); KeysIn(Keys.Escape, Keys.Escape);
            KeysIn(Keys.H, Keys.Tab); Frame("Resistance"); KeysIn(Keys.Escape);
            KeysIn(Keys.W); Frame("Equipment"); KeysIn(Keys.Tab); Frame("Skills"); KeysIn(Keys.Escape);
            KeysIn(Keys.V); Frame("Town"); KeysIn(Keys.Enter);
            while (a.Walking) a.StepRoute();
            Check(a.Visible(1).Any(n => n.Role == Role.Recruit), "tavern route");
            KeysIn(Keys.T);
            if (a.title == "話しかける相手") KeysIn(Keys.Enter);
            Frame("Dialog"); KeysIn(Keys.Enter);
            Check(a.g.Rumors.Any(r => r.Level > 0), "talk");
            KeysIn(Keys.J); Frame("Rumors"); KeysIn(Keys.Tab, Keys.Escape, Keys.X, Keys.Enter, Keys.Escape, Keys.Escape, Keys.Shift | Keys.S);
            var saved = a.g;
            a = new Adventure(file);
            KeysIn(Keys.Enter);
            Check(a.active && a.page == Page.Play && a.g.State == saved.State && a.g.Year == saved.Year && a.g.Turn == saved.Turn &&
                a.g.History.SequenceEqual(saved.History) && a.P.Name == saved.Player.Name && a.P.Weapon?.Id == saved.Player.Weapon?.Id &&
                a.P.X == saved.Player.X && a.g.Rumors[0].Level == saved.Rumors[0].Level, "save roundtrip " + a.notice);
            report.Add($"PASS movement, rumor and save/load {new FileInfo(temp).Length:N0} bytes");
            var player = a.P;
            KeysIn(Keys.B);
            Check(a.rows.All(r => !r.Name.Contains("暴動") && !r.Name.Contains("襲撃")), "手動の襲撃項目が残っている");
            KeysIn(Keys.Escape);
            var victim = a.Visible(1).First(n => n.Role == Role.Recruit);
            Sim.ElementHit(a.g, player, victim, 1, 20000, "物理", "渾身の一撃");
            Check(!victim.Alive && a.g.Raids.Contains(a.Here.SiteId) && a.g.History[^1].Text.Contains("襲撃") &&
                a.g.Actors.Any(n => n.Hostile && n.Role == Role.Guard && n.SiteId == a.Here.SiteId), "automatic raid");
            a.P.Hp[1] = 1; a.P.Poison = 1;
            KeysIn(Keys.Space); Check(a.page == Page.Dead, "death screen"); Frame("Death");
            KeysIn(Keys.B);
            Check(a.page == Page.Title && !a.active, "save from the grave");
            a = new Adventure(file);
            KeysIn(Keys.A);
            Check(a.page == Page.Dead && a.P.Name == player.Name && a.g.Year == 501, "restore grave before succession");
            KeysIn(Keys.A);
            Check(a.g.Year == 503 && a.g.AwaitingHeir && a.page == Page.Create, "succession");
            a = new Adventure(file);
            KeysIn(Keys.Enter, Keys.Shift | Keys.Enter);
            Check(a.page == Page.Play && a.P.Id != player.Id && a.P.Alive && a.g.Year == 503 && !a.g.AwaitingHeir, "new hero");
            Check(a.g.Ground.Any(i => i.Id == saved.Player.Weapon!.Id), "inherited loot");
            Check(a.g.Actors.All(n => n.Role != Role.Guard || !n.Alive || !n.Hostile), "guard hostility carried to heir");
            report.Add("PASS automatic raid, death, wait two years, reload and create successor");
            foreach (Keys key in new[] { Keys.T, Keys.B, Keys.G, Keys.P, Keys.M, Keys.H, Keys.J, Keys.R, Keys.K, Keys.F1, Keys.L, Keys.I, Keys.Escape })
            {
                a.page = Page.Play; a.Key(key); a.Draw(canvas);
            }
        }
        finally
        {
            foreach (var path in new[] { temp, file.Museum.FilePath })
            {
                File.Delete(path); File.Delete(path + ".bak"); File.Delete(path + ".tmp");
            }
        }
    }
}
