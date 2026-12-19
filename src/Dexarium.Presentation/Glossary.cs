namespace Dexarium.Presentation;

public enum HelpTopic
{
    Seen, Caught, Registered, Collected, Missing, Unregistered, LivingDex, ShinyDex, Forms,
    Legality, Stats, Training, Shiny, Original, Working, Representation, Provenance, Hash, Trainer, MovePP, DVs, Experience, Pokerus, CatchRate, Met, Atlas, UniversalTransfer
}

public static class Glossary
{
    public static (string Title,string Text) Get(HelpTopic topic)=>topic switch
    {
        HelpTopic.UniversalTransfer=>("Universal Transfer","Custom conversion between game formats. Dexarium remembers data the destination cannot store. Review synthetic values and keep your archive; exported Pokémon alone cannot restore that history. Existing transfer rules stay separate."),
        HelpTopic.Atlas=>("Save Atlas","Each game lights up when it has a labeled save. Shared layouts need a game label in the Analyzer. The dotted paths group games by generation and do not indicate transfer compatibility."),
        HelpTopic.MovePP=>("Power Points","PP is how many times a move can be used. PP Ups raise the maximum. Changing a move resets its boosts and fills its PP."),
        HelpTopic.DVs=>("Linked traits","Color, gender and Unown letters depend on DVs. Changing one can affect other traits. Review the new stats and appearance before saving."),
        HelpTopic.Experience=>("Level and experience","Change either level or experience per step. Changing level sets experience to the start of that level. Stats update at preview."),
        HelpTopic.Pokerus=>("Pokérus","A virus that helps training. The strain determines how long it can spread. A nonzero strain with zero days means the Pokémon has recovered."),
        HelpTopic.CatchRate=>("Catch rate","Generation I stores the species’ catch rate. This byte can become a held item when transferred to Generation II."),
        HelpTopic.Met=>("Caught data","Generations III–V store encounter location and level. Crystal can also record the time of day. A trade can carry this information to another game."),
        HelpTopic.Seen=>("Seen","This game records that you encountered the species. You may never have caught it."),
        HelpTopic.Caught=>("Caught","This save records that you obtained the species. It stays caught even after a trade or release."),
        HelpTopic.Registered=>("Registered","At least one active save marks this species as caught. Seeing it alone doesn’t count. The record covers the species regardless of form or color."),
        HelpTopic.Collected=>("Collected","You currently have a matching Pokémon in the Bank or an active save’s party or PC. Choose Bank only to exclude saves."),
        HelpTopic.Missing=>("Missing","No matching Pokémon is in the selected collection. A species can still be registered after you trade it away."),
        HelpTopic.Unregistered=>("Unregistered","No active save marks this species as caught and you have no matching copy in the selected collection."),
        HelpTopic.LivingDex=>("Living Dex","Keep a Pokémon of each species. A species earns a star when you currently hold every tracked form in this view. Past catches alone never earn a star."),
        HelpTopic.ShinyDex=>("Shiny Living Dex","Only currently held Pokémon with rare alternate colors count here. A star requires a shiny copy of each tracked form."),
        HelpTopic.Forms=>("Forms","Some species have distinct versions, like Unown’s letters. Each form you currently hold counts once. Battle-only changes are excluded."),
        HelpTopic.Legality=>("Legality","Valid means PKHeX checks passed. Valid* also passes, with a note about an unusual detail. Illegal means a check failed. Unavailable means no reliable result. Passing can’t prove how a Pokémon was obtained."),
        HelpTopic.Stats=>("Stats","HP measures endurance. Attack and Defense affect physical damage. Speed helps decide who moves first. Special affects special moves."),
        HelpTopic.Training=>("Stat training","In Generations I–II, DVs (0–15) and stat experience affect stats. From Generation III, IVs (0–31) are innate. Training earns EVs, up to 255 per stat and 510 total."),
        HelpTopic.Shiny=>("Shiny Pokémon","A rare color variation. In Generations I and II, certain combinations of built-in stat values (DVs) determine shininess. Generation I games don’t show the colors."),
        HelpTopic.Original=>("Original save","The exact file you imported. Dexarium keeps its contents unchanged so you can export the original again."),
        HelpTopic.Working=>("Working save","The copy inside your archive that reflects moves and transfers. Export it to play with those changes. Your original file stays unchanged."),
        HelpTopic.Representation=>("Representation","One stored version of a Pokémon, such as the original or a converted version. Multiple versions of one Pokémon don’t add extra Living Dex entries."),
        HelpTopic.Provenance=>("Provenance","The recorded history of this Pokémon in Dexarium, including its source, moves between locations and changes to its data."),
        HelpTopic.Hash=>("SHA-256","A fingerprint of the file’s contents. Matching fingerprints help verify that the bytes stayed the same, even if the filename changed."),
        HelpTopic.Trainer=>("Original Trainer","The trainer name and ID recorded when the Pokémon was obtained. Trading can change who owns it without changing this record."),
        _=>throw new ArgumentOutOfRangeException(nameof(topic))
    };
}
