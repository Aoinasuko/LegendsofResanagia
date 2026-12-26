using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    enum ModPrompt { None, Trust, Restart, Discard, Quit, Reload }
    const int ModsPageSize = 14;
    const string ModCommands = "LR";
    ModCatalog? catalog;
    ModPrompt modPrompt;
    string modRoot = "";
    string modProblem = "", modFailure = "";
    List<ContentPack> modPreview = [];
    internal Action? RestartGame;
    static bool RepairingMods => ContentPacks.RecoveryError != null;

    void OpenMods(string? root = null)
    {
        page = Page.Mods;
        pageVisits.Clear();
        detailPage = 0;
        cursor = 0;
        modPrompt = ModPrompt.None;
        modProblem = modFailure = "";
        modPreview.Clear();
        catalog = null;
        modRoot = root ?? ContentPacks.Root;
        try
        {
            catalog = new ModCatalog(modRoot);
            // A newly installed DLL starts unchecked until the player opts in.
            foreach (var row in catalog.Entries)
                if (row.Enabled && row.WithCode && !row.Allowed) row.SetEnabled(false);
            PreviewMods();
        }
        catch (Exception ex) { modFailure = ex.GetBaseException().Message; }
    }

    void PreviewMods()
    {
        modProblem = modFailure = "";
        modPreview.Clear();
        try { modPreview = catalog!.Resolve(); }
        catch (Exception ex) { modProblem = ex.GetBaseException().Message; }
    }

    void LeaveMods()
    {
        if (RepairingMods) Exit = true;
        else { page = Page.Title; cursor = 3; }
        catalog = null;
    }

    void ModsKey(Keys key, bool shift)
    {
        if (modPrompt != ModPrompt.None)
        {
            if (key is Keys.N or Keys.Escape) { modPrompt = ModPrompt.None; return; }
            if (key != Keys.Y) return;
            var choice = modPrompt;
            modPrompt = ModPrompt.None;
            if (choice is ModPrompt.Discard or ModPrompt.Quit) { LeaveMods(); return; }
            if (choice == ModPrompt.Reload) { OpenMods(modRoot); return; }
            if (catalog == null) return;
            if (choice == ModPrompt.Trust)
            {
                catalog.Entries[cursor].SetEnabled(true, trustCode: true);
                PreviewMods();
                return;
            }
            bool saved = false;
            try
            {
                if (RestartGame == null) throw new InvalidOperationException(Loc.T("Mods.NoPath"));
                catalog.Save();
                saved = true;
                RestartGame();
                Exit = true;
            }
            catch (Exception ex)
            {
                if (saved) OpenMods(modRoot);
                modFailure = Loc.T(saved ? "Mods.RestartFailed" : "Mods.WriteFailed", ex.GetBaseException().Message);
            }
            return;
        }

        if (Direction(key).X != 0)
        {
            detailPage = Cycle(detailPage + Direction(key).X, ModInfo().Length);
            return;
        }
        detailPage = 0;
        if (key == Keys.Escape)
        {
            if (RepairingMods) modPrompt = ModPrompt.Quit;
            else if (catalog?.Dirty == true) modPrompt = ModPrompt.Discard;
            else LeaveMods();
            return;
        }
        if (key == Keys.L)
        {
            if (catalog?.Dirty == true) modPrompt = ModPrompt.Reload;
            else OpenMods(modRoot);
            return;
        }
        if (catalog == null) return;
        if (key == Keys.R)
        {
            PreviewMods();
            if (modProblem.Length == 0) modPrompt = ModPrompt.Restart;
            return;
        }
        int count = catalog.Entries.Count;
        if (count == 0) return;
        if (IsTurn(key)) { cursor = TurnSimple(cursor, ModsPageSize, count, Step(key, shift)); return; }
        if (key is >= Keys.A and <= Keys.Z)
        {
            int first = MenuLetters.Start(cursor, ModsPageSize);
            int choice = MenuLetters.Index(key, Math.Min(count - first, ModsPageSize), ModCommands);
            if (choice < 0) return;
            cursor = first + choice;
            key = Keys.Enter;
        }
        switch (key)
        {
            case Keys.Space:
            case Keys.Enter:
                var entry = catalog.Entries[cursor];
                if (!entry.Enabled && entry.WithCode) { modPrompt = ModPrompt.Trust; return; }
                entry.SetEnabled(!entry.Enabled);
                PreviewMods();
                break;
            default:
                int start = MenuLetters.Start(cursor, ModsPageSize);
                cursor = MoveRow(key, cursor, start, Math.Min(count - start, ModsPageSize));
                break;
        }
    }

    string[][] ModInfo()
    {
        string issue = modFailure.Length != 0 ? modFailure : modProblem;
        if (issue == "" && ContentPacks.RecoveryError is { Length: > 0 } error)
            issue = Loc.T("Mods.Repair") + "\n" + error;
        if (catalog == null || catalog.Entries.Count == 0)
            return SplitText(string.Join('\n', issue, Loc.T("Mods.Layout"), Loc.T("Mods.Folder"), ContentPacks.ModsPath(modRoot)));
        var item = catalog.Entries[cursor];
        string req = string.Join(", ", item.Requires);
        string conflict = string.Join(", ", item.Conflicts);
        return SplitText(string.Join('\n', issue, $"{item.Id}    v{item.Revision}    API {item.Api?.ToString() ?? "-"}",
            Loc.T(ContentPacks.Ordered.Any(p => p.Id == item.Id) ? "Mods.Loaded" : "Mods.Unloaded"),
            item.WithCode ? Loc.T(item.Allowed ? "Mods.Trusted" : "Mods.Dll") : "",
            Loc.T("Mods.Requires"), req == "" ? "-" : req, Loc.T("Mods.Conflicts"), conflict == "" ? "-" : conflict,
            Loc.T("Mods.Folder"), Path.Combine("Mods", Path.GetFileName(item.Directory)), Loc.T("Mods.Guide"),
            Loc.T("Mods.Legend"), Loc.T("Mods.Core", Program.Release)));
    }

    void DrawMods(Grid c)
    {
        var entries = catalog?.Entries ?? [];
        int first = MenuLetters.Start(cursor, ModsPageSize);
        int n = Math.Min(entries.Count - first, ModsPageSize);
        int pages = Math.Max(1, (entries.Count + ModsPageSize - 1) / ModsPageSize);
        ListHead(c, Loc.T("Mods.Title") + "  " + Loc.T("Mods.Count", entries.Count(m => m.Enabled), entries.Count, ModApi.Version),
            Loc.T("Mods.Pending"), first / ModsPageSize + 1, pages, n == 0 ? 0 : cursor + 1, entries.Count);
        for (int i = first; i < first + n; i++)
        {
            var mod = entries[i];
            int order = modPreview.FindIndex(p => p.Id == mod.Id);
            string mark = (mod.Enabled ? "[+]" : "[ ]") + (mod.Changed ? "* " : "  ");
            ListLine(c, i - first, mark + Grid.Cut(mod.Name, 42), i == cursor, mod.Enabled ? Paper : Dim, ModCommands);
            if (mod.WithCode) c.Print(55, i - first + 2, "DLL", Lilac);
            if (order > 0) c.Print(60, i - first + 2, $"{order,3}", Dim, width: 6);
        }
        if (n == 0) c.Paragraph(2, 2, 64, Loc.T(catalog == null ? "Mods.Broken" : "Mods.Empty"), Dim);
        var info = ModInfo();
        ReadPane(c, n == 0 ? Loc.T("Mods.Install") : entries[cursor].Name, info, detailPage, modFailure != "" || modProblem != "" ? Coral : Paper);
        if (modPrompt != ModPrompt.None)
        {
            string warning = modPrompt switch
            {
                ModPrompt.Trust => Loc.T("Mods.Trust", entries[cursor].Id),
                ModPrompt.Restart => Loc.T("Mods.Restart"),
                ModPrompt.Quit => Loc.T("Mods.Quit"),
                ModPrompt.Reload => Loc.T("Mods.Reload"),
                _ => Loc.T("Mods.Discard")
            };
            c.Fill(0, 35, Grid.W, 9, Ink.Void);
            c.Paragraph(2, 35, 132, warning, modPrompt == ModPrompt.Trust ? Coral : White, 8);
            c.Print(2, 43, Loc.T("Prompt.Confirm"), Sun);
            return;
        }
        Guide(c, n, info.Length > 1, pages > 1, n > 0, ModCommands,
            Ui(catalog != null ? "Mod" : "Reload"), RepairingMods ? "Quit" : "Back");
    }
}
