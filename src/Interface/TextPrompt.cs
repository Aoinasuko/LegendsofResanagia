namespace Resanagia;

internal sealed partial class Adventure
{
    sealed record TextPrompt(string Title, string Initial, int Max, Action<string> Accept, Action Cancel, bool Numeric);
    TextPrompt? prompt;

    void Prompt(string heading, string initial, int max, Action<string> accept, Action cancel, bool numeric = false)
    {
        prompt = new(heading, initial, max, accept, cancel, numeric);
        Editing = true;
    }

    public void CancelText()
    {
        Editing = false;
        if (prompt is not { } current) { CancelInscription(); return; }
        prompt = null;
        current.Cancel();
    }
}
