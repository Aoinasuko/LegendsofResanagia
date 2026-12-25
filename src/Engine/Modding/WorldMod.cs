namespace Resanagia;

// Isolate an individual definition if its external code fails in play.
internal static class WorldMod
{
    internal static T Try<T>(Game g, DefinitionBehavior handler, T fallback, Func<T> execute)
    {
        if (!ModHooks.Enabled(handler)) return fallback;
        try { return execute(); }
        catch (Exception ex) { ModHooks.Failed(g, handler, ex); return fallback; }
    }

    internal static void Notify(Game g, DefinitionBehavior handler, Action call)
    {
        if (!ModHooks.Enabled(handler)) return;
        try { call(); }
        catch (Exception ex) { ModHooks.Failed(g, handler, ex); }
    }
}
