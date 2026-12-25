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

    void ModsKey(Keys key)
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
            case Keys.Home: cursor = 0; break;
            case Keys.End: cursor = count - 1; break;
            case Keys.PageUp: cursor = Math.Max(0, cursor - ModsPageSize); break;
            case Keys.PageDown: cursor = Math.Min(count - 1, cursor + ModsPageSize); break;
            case Keys.Space:
            case Keys.Enter:
                var entry = catalog.Entries[cursor];
                if (!entry.Enabled && entry.WithCode) { modPrompt = ModPrompt.Trust; return; }
                entry.SetEnabled(!entry.Enabled);
                PreviewMods();
                break;
            default: cursor = Cycle(cursor + Direction(key).Y, count); break;
        }
    }

    void DrawMods(Grid c)
    {
        c.Clear();
        var entries = catalog?.Entries ?? [];
        if (modPrompt != ModPrompt.None)
        {
            c.Print(25, 15, Loc.T("Mods.Title"), modPrompt == ModPrompt.Trust ? Coral : Gold);
            string question = modPrompt switch
            {
                ModPrompt.Trust => Loc.T("Mods.Trust", entries[cursor].Id),
                ModPrompt.Restart => Loc.T("Mods.Restart"),
                ModPrompt.Quit => Loc.T("Mods.Quit"),
                ModPrompt.Reload => Loc.T("Mods.Reload"),
                _ => Loc.T("Mods.Discard")
            };
            c.Paragraph(25, 18, 86, question, White, 7);
            c.Print(25, 26, Loc.T("Mods.Confirm"), Aqua);
            return;
        }
        int first = MenuLetters.Start(cursor, ModsPageSize);
        c.Print(7, 2, Loc.T("Mods.Title"), Gold);
        c.Print(88, 2, Loc.T("Mods.Count", entries.Count(m => m.Enabled), entries.Count, ModApi.Version), Dim);
        c.Print(7, 6, Loc.T("Mods.Pending"), Aqua);
        if (entries.Count > 0) c.Print(48, 6, $"{cursor + 1} / {entries.Count}", Dim);
        c.Print(11, 8, "[+]   Core", Dim);
        c.Print(44, 8, Loc.T("Mods.Core", Program.Release), Dim);
        for (int i = first; i < Math.Min(first + ModsPageSize, entries.Count); i++)
        {
            int y = 10 + i - first;
            var mod = entries[i];
            MenuLetters.Mark(c, 5, y, i - first, cursor == i, ModCommands);
            c.Print(11, y, mod.Enabled ? "[+]" : "[ ]", mod.Enabled ? Moss : Dim);
            if (mod.Changed) c.Print(15, y, "*", Gold);
            c.Print(17, y, Grid.Cut(mod.Name, 34), cursor == i ? Aqua : mod.Enabled ? Paper : Dim);
            if (mod.WithCode) c.Print(52, y, "DLL", Lilac);
            int order = modPreview.FindIndex(p => p.Id == mod.Id);
            if (order > 0) c.Print(56, y, $"{order,3}", Dim, width: 4);
        }
        if (entries.Count == 0)
        {
            c.Paragraph(9, 12, 48, Loc.T(catalog == null ? "Mods.Broken" : "Mods.Empty"), Paper, 7);
            c.Print(67, 6, Loc.T("Mods.Install"), Gold);
            c.Paragraph(67, 9, 60, Loc.T("Mods.Layout"), Paper, 6);
            c.Print(67, 17, Loc.T("Mods.Folder"), Aqua);
            c.Paragraph(67, 19, 60, ContentPacks.ModsPath(modRoot), Dim, 6);
        }
        else
        {
            var item = entries[cursor];
            string req = string.Join(", ", item.Requires);
            string conflict = string.Join(", ", item.Conflicts);
            c.Print(67, 6, Grid.Cut(item.Name, 61), Gold);
            c.Print(67, 8, Grid.Cut($"{item.Id}    v{item.Revision}    API {item.Api?.ToString() ?? "-"}", 61), Paper);
            c.Print(67, 10, Loc.T(ContentPacks.Ordered.Any(p => p.Id == item.Id) ? "Mods.Loaded" : "Mods.Unloaded"), Dim);
            c.Print(67, 12, Loc.T("Mods.Requires"), Aqua);
            c.Paragraph(67, 13, 60, req == "" ? "-" : req, Paper, 3);
            c.Print(67, 16, Loc.T("Mods.Conflicts"), Coral);
            c.Paragraph(67, 17, 60, conflict == "" ? "-" : conflict, Paper, 3);
            c.Print(67, 20, Loc.T("Mods.Folder"), Aqua);
            c.Paragraph(67, 21, 60, Path.Combine("Mods", Path.GetFileName(item.Directory)), Dim, 3);
            if (item.WithCode) c.Print(67, 25, Loc.T(item.Allowed ? "Mods.Trusted" : "Mods.Dll"), Lilac);
        }
        if (entries.Count > 0) c.Print(7, 25, Loc.T("Mods.Legend"), Dim);
        string issue = modFailure.Length != 0 ? modFailure : modProblem;
        if (issue != "")
            c.Paragraph(7, 29, 121, issue, Coral, 6);
        else if (ContentPacks.RecoveryError is { Length: > 0 } error)
        {
            c.Print(7, 29, Loc.T("Mods.Repair"), Sun);
            c.Paragraph(7, 31, 121, error, Dim, 5);
        }
        else
            c.Paragraph(7, 29, 121, Loc.T("Mods.Guide"), Paper, 6);
        if (catalog != null) c.Print(7, 38, Loc.T("Mods.Keys"), Aqua);
        c.Print(7, 40, Loc.T(RepairingMods ? "Mods.RecoveryKeys" : "Mods.MoreKeys"), Dim);
    }
}
