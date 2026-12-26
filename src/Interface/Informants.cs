using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    static readonly string JournalTabs = Loc.T("UI.Informants.JournalTabs.01");
    static string JobName(Actor a) => a.Informant && a.Facility == Facility.Tavern ? Loc.T("UI.Informants.JobName.01") : Roles[(int)a.Role];

    void Notes()
    {
        var notes = P.FieldNotes.AsEnumerable().Reverse().Select(n => new Row(n.Title, n.Text, null, Moss)).ToList();
        notes.AddRange(WorldSecrets.Heard(g).Select(s => new Row(Loc.T("WorldSecrets.Entry", s.Title), s.Text, null, Gold)));
        if (notes.Count == 0) notes.Add(new(Loc.T("UI.Informants.Notes.01"), Loc.T("UI.Informants.Notes.02")));
        Open(Loc.T("UI.Informants.Notes.03"), notes, null, 0, JournalTabs, () =>
        {
            if (TabStep < 0) Journal(true); else CreatureBook();
        });
    }

    IEnumerable<Actor> Sightings()
    {
        CreatureLore.ObserveVisible(g);
        return g.Actors.Where(a => g.CreatureRecords.ContainsKey(a.Id))
            .OrderByDescending(a => a.Alive && Sim.CanSee(g, a))
            .ThenByDescending(a => g.CreatureRecords[a.Id].Number);
    }

    string SightingName(Actor a) => Loc.T("UI.Informants.SightingName.01", g.CreatureRecords[a.Id].Number, a.DisplayName(g)) + (a.Alive ? "" : Loc.T("UI.Informants.SightingName.02"));

    void CreatureBook(Actor? focus = null)
    {
        var seen = Sightings().ToList();
        var entries = seen.Select(a => new Row($"[{CreatureLore.Label(g, a)}]  {SightingName(a)}",
            Profile(a) + Loc.T("UI.Informants.CreatureBook.01", g.CreatureRecords[a.Id].FirstSight), null,
            !a.Alive ? Dim : CreatureLore.Certain(g, a) ? Aqua : a.Hostile ? Coral : Paper)).ToList();
        if (entries.Count == 0) entries.Add(new(Loc.T("UI.Informants.CreatureBook.02"),
            Loc.T("UI.Informants.CreatureBook.03")));
        Open(Loc.T("UI.Informants.CreatureBook.04"), entries, null, focus == null ? 0 : seen.IndexOf(focus), JournalTabs, () =>
        {
            if (TabStep < 0) Notes(); else Journal();
        });
    }

    void CreatureOffers(Actor broker, int selected = 0)
    {
        int limit = CreatureLore.Limit(broker);
        var options = Sightings().Where(a => !Perception.Hidden(g, a) && !CreatureLore.Certain(g, a)).OrderBy(a => a.Level > limit);
        var offers = options.Select((a, index) =>
        {
            bool available = a.Level <= limit;
            int price = CreatureLore.Price(a);
            string cost = !available ? Loc.T("UI.Informants.CreatureOffers.01") : $"{price} G";
            string info = !available ? Loc.T("UI.Informants.CreatureOffers.02", limit) :
                Loc.T("UI.Informants.CreatureOffers.03", CreatureLore.Label(g, a), price, P.Gold);
            string detail = info + Loc.T("UI.Informants.CreatureOffers.04", g.CreatureRecords[a.Id].FirstSight, Profile(a));
            void Buy()
            {
                bool bought = false;
                Act(() => bought = Society.BuyCreatureLore(g, broker, a));
                if (bought && page == Page.Play) CreatureBook(a);
            }
            void Ask() => Confirm(Loc.T("UI.Informants.Ask.01"), Loc.T("UI.Informants.Ask.02", SightingName(a), info, broker.Name),
                Buy, () => CreatureOffers(broker, index));
            bool payable = available && P.Gold >= price;
            if (available && !payable) detail = Loc.T("UI.Informants.CreatureOffers.05") + detail;
            return new Row($"{cost}   {SightingName(a)}", detail, payable ? Ask : null, payable ? Gold : Dim);
        }).ToList();
        if (offers.Count == 0) offers.Add(new(Loc.T("UI.Informants.CreatureOffers.06"),
            Loc.T("UI.Informants.CreatureOffers.07")));
        Open(Loc.T("UI.Informants.CreatureOffers.08", limit, P.Gold), offers, () => Meet(broker), selected);
    }

    Row FlasiaOffer(Actor broker)
    {
        int fee = SocialServices.Flasia;
        var sites = Society.FlasiaLeads(g, broker).ToList();
        string name = Loc.T("FlasiaLead.Offer", fee);
        if (sites.Count == 0)
            return new(name, Loc.T("FlasiaLead.None", Society.FlasiaRange), null, Dim);
        string details = Loc.T("FlasiaLead.Stock", Society.FlasiaRange, sites.Count, P.Gold) + "\n" + Society.FlasiaDeadline(g);
        void Choose()
        {
            var choices = sites.Select(site =>
            {
                string label = Loc.T("FlasiaLead.Candidate", Loc.T("FlasiaLead." + site.FlasiaType), site.MinLevel,
                    broker.Distance(site.X, site.Y));
                void Buy()
                {
                    bool bought = false;
                    Act(() => bought = Society.BuyFlasiaLead(g, broker, site));
                    if (bought && page == Page.Play && g.Site(site.Id) == site) Atlas(site.X, site.Y);
                }
                return new Row(label, details, Buy, Aqua);
            });
            Open(name, choices, () => Meet(broker));
        }
        return new(name, details, P.Gold >= fee ? Choose : null, P.Gold >= fee ? Gold : Dim);
    }

    void InformantActions(Actor a, List<Row> menu)
    {
        if (!a.Informant || a.Facility != Facility.Tavern) return;
        string balance = Loc.T("UI.Informants.InformantActions.01", P.Gold);
        void Offer(Intelligence type, string name, string text, int color) =>
            menu.Add(new($"{name}    {Society.Fee(type)} G", text + balance + Loc.T("UI.Informants.Offer.01"),
                () => Act(() => Society.BuyInformation(g, a, type)), color));

        Offer(Intelligence.Hearsay, Loc.T("UI.Informants.InformantActions.02"), Loc.T("UI.Informants.InformantActions.03"), Gold);
        Offer(Intelligence.Investigation, Loc.T("UI.Informants.InformantActions.04"), Loc.T("UI.Informants.InformantActions.05"), Aqua);
        Offer(Intelligence.Lesson, Loc.T("UI.Informants.InformantActions.06"), Loc.T("UI.Informants.InformantActions.07"), Moss);
        int remaining = WorldSecrets.Unheard(g).Count();
        bool canBuy = remaining > 0 && P.Gold >= WorldSecrets.Fee;
        string details = remaining == 0 ? Loc.T("WorldSecrets.Complete") : Loc.T("WorldSecrets.Info", remaining, P.Gold);
        menu.Add(new(Loc.T("WorldSecrets.Offer", WorldSecrets.Fee), details + Loc.T("WorldSecrets.Review"),
            canBuy ? () => Act(() => Society.BuyWorldSecret(g, a)) : null, canBuy ? Gold : Dim));
        menu.Add(new(Loc.T("UI.Informants.InformantActions.08"), Loc.T("UI.Informants.InformantActions.09") +
            Loc.T("Services.Lore", CreatureLore.Limit(a), SocialServices.PerLevel, SocialServices.ExtraLevels) +
            balance, () => CreatureOffers(a), Aqua));
        menu.Add(new(Loc.T("Services.Appraise", SocialServices.Appraisal), Loc.T("UI.Informants.InformantActions.12", P.Gold), () =>
            Open(Loc.T("Services.Appraisal", SocialServices.Appraisal), Appraisable().Select(i =>
                CarriedItem(i, () => Act(() => Society.Appraise(g, a, i)))), () => Meet(a)), Gold));
        menu.Add(FlasiaOffer(a));
    }
}
