namespace Resanagia;

internal sealed partial class Adventure
{
    void InteractDirection(Keys key)
    {
        if (key == Keys.Escape) { CloseMenu(); return; }
        var (dx, dy) = Direction(key);
        if (dx == 0 && dy == 0 && key is not (Keys.NumPad5 or Keys.Decimal or Keys.OemPeriod)) return;
        var target = g.Occupant(P.X + dx, P.Y + dy, P.Z);
        if (target == null || !Sim.CanSee(g, target))
        {
            notice = Loc.T("Interaction.Empty");
            return;
        }
        Meet(target);
    }

    void NamePet(Actor pet)
    {
        string previous = pet.DisplayName(g);
        Prompt(Loc.T("Interaction.PetPrompt", previous), previous, 16, name =>
        {
            if (name.Length > 0 && name != previous)
            {
                pet.Name = name;
                g.Log(Loc.T("Interaction.Named", previous, name));
            }
            Meet(pet);
        }, () => Meet(pet));
    }
}
