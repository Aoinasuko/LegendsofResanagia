namespace Resanagia;

internal sealed partial class Adventure
{
    void NamePet(Actor pet)
    {
        string previous = TargetName(pet);
        // Only the given name is editable. A species label and its quotation
        // marks must never become part of the name on a second rename.
        string initial = ItemLevels.IsElite(pet) && !Perception.Hidden(g, pet) && P.Hallucination <= 0 ? pet.Name : previous;
        Prompt(Loc.T("Interaction.PetPrompt", previous), initial, 16, name =>
        {
            if (name.Length > 0 && name != initial && name != previous)
            {
                pet.Name = name;
                g.Log(Loc.T("Interaction.Named", previous, TargetName(pet)));
            }
            Meet(pet);
        }, () => Meet(pet));
    }
}
