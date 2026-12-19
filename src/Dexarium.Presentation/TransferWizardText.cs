using Dexarium.Application;
using Dexarium.Domain;

namespace Dexarium.Presentation;

public static class TransferWizardText
{
    public const string Consent="I approve the changes shown above and will keep this Dexarium archive so I can recover earlier details.";
    public const string UniversalExplanation="Universal Transfer makes a custom copy for another game. Some details may need to change. You will choose how to handle conflicts and review everything before it moves.";
    public const string Preservation="Your original Pokémon and imported saves stay saved in this archive. A later return can restore remembered details; if you edit the Pokémon along the way, Dexarium will ask which version to use. Keep the archive—an exported Pokémon file cannot recover all of that history.";
    public static string Title(TransferStep step)=>step switch {TransferStep.Destination=>"Destination",TransferStep.Prepare=>"Prepare",_=>"Review and confirm"};
    public static int Unresolved(TransferPreview p,IReadOnlyDictionary<string,string> choices)
    {
        var keys=p.Moves.Where(m=>!m.Resolved).Select(m=>m.Key).ToHashSet(StringComparer.Ordinal);
        foreach(var q in p.Decisions.Where(q=>choices.GetValueOrDefault(q.Key) is not ("current" or "earlier")))keys.Add("restore."+q.Key);
        foreach(var issue in p.Plan?.Issues??[])
            if(issue.Kind==CompatibilityKind.Choice && !issue.Resolved)keys.Add(issue.Key);
        return keys.Count;
    }
    public static string Field(string key)=>key switch {
        "PID" or "DV16"=>"Linked natural traits", "SID16"=>"Trainer details", "TID16"=>"Trainer ID",
        "Version"=>"Original game", "MetLocation"=>"Where it was met", "MetLevel"=>"Level when met",
        "OriginalTrainerName"=>"Original Trainer name", "EXP"=>"Experience", "Nature"=>"Nature",
        "Ability" or "AbilityNumber"=>"Ability", "Language"=>"Language", "Nickname"=>"Nickname",
        _ when key.StartsWith("IV_",StringComparison.Ordinal)=>"Natural stats",
        _ when key.StartsWith("EV_",StringComparison.Ordinal)=>"Training",
        _ when key.StartsWith("raw.",StringComparison.Ordinal)=>"Stored text",
        _ when key.Contains("PPUps",StringComparison.Ordinal)=>"Extra move uses",
        _ when key.Contains("_PP",StringComparison.Ordinal)=>"Remaining move uses",
        _ when key.StartsWith("Relearn",StringComparison.Ordinal)=>"Remembered learning moves",
        _ when key.StartsWith("Move",StringComparison.Ordinal)=>"Move "+new string(key.Where(char.IsDigit).ToArray()),
        _=>"Other saved details"};
    public static string MoveReason(UniversalMoveReview m,string game)=>
        m.Reason.Contains("same move in two slots",StringComparison.Ordinal)?$"{m.Name} is selected twice. Choose a different move for one position.":m.State switch {
            UniversalMoveState.Absent=>$"{m.Name} is not available in {game}. Choose a supported replacement, leave this move out, or cancel.",
            UniversalMoveState.HistoryRequired=>$"Dexarium cannot confirm how this Pokémon could have learned {m.Name} in {game}. It may need breeding, an earlier evolution or a special event. Choose a verified replacement, or explicitly keep it with an unverified history.",
            _=>$"There is no verified way for this Pokémon to learn {m.Name} at its current level in {game}. Choose a supported replacement, leave this move out, or cancel."};
    public static string Acquisition(string method)=>method.Replace("TM / HM","Taught by an item",StringComparison.Ordinal)
        .Replace("Level-up","Learned by leveling up",StringComparison.Ordinal);
    public static string Blocker(CompatibilityIssue issue,string game)=>issue.Key switch {
        "species" or "form.identity"=>$"This Pokémon or form cannot be kept in {game}. Choose another destination; Dexarium will not replace it with a different form.",
        "egg"=>"This transfer cannot safely move an Egg. Hatch it in its game first.",
        "linked"=>"This Pokémon has attached Mail, seals or a fusion link that cannot be separated safely here. Handle it in its game first.",
        "storage"=>$"Choose a PC box rather than a party slot for this Pokémon in {game}. Use Back to change storage.",
        "trainer"=>$"{game} cannot keep the Original Trainer name or nickname exactly. Choose another destination.",
        "traits"=>"This game's rules cannot keep the Pokémon's color, gender and natural stats together. Choose another destination.",
        "item.action"=>"That item action is unavailable. Choose to keep the item in Dexarium instead.",
        "title.fields"=>$"This Pokémon's form, item or other saved details do not pass {game}'s checks. See the diagnostic details or choose another destination.",
        _=>$"A required check for {game} has not passed: {issue.Title}. See the diagnostic details before continuing."};
    public static string[] Automatic(TransferPreview p)=>p.Changes.Select(f=>Field(f.Key)).Distinct().ToArray();
    public static string Custody(UniversalItemCustody item)=>item.State switch {
        "Attached"=>$"{item.Name} · with this Pokémon in the destination",
        "MetadataOnly"=>$"{item.Name} · remembered in Dexarium, not added to a Bag",
        "BagDeposited"=>$"{item.Name} · recorded as being in a Bag; not recreated here",
        _=>$"{item.Name} · its current location is unknown, so it will not be recreated"};
    public static string ItemSummary(UniversalItemPlan item)=>item.Custody.Length==0?"No held item":string.Join("\n",item.Custody.Select(Custody));
    public static string[] ReviewMoves(TransferPreview plan,IReadOnlyList<string> current,Func<string,string> name)
    {
        var rows=TransferDetails.Moves(plan,current,name);
        return rows.Length==0?["No moves stored"]:rows.Select(r=>$"{r.Before} → {r.After}").ToArray();
    }

    public static string Plain(string value)=>value.Replace("synthetic origin","a game label used for compatibility",StringComparison.Ordinal)
        .Replace("synthetic values","values used for compatibility",StringComparison.Ordinal)
        .Replace("synthetic","used for compatibility",StringComparison.Ordinal)
        .Replace("immutable representations","saved originals",StringComparison.Ordinal)
        .Replace("immutable representation","saved original",StringComparison.Ordinal);
    public static string? OriginWarning(TransferPreview p)=>UniversalText.Paragraphs(p.Warning)
        .Where(t=>t.StartsWith("The true origin is",StringComparison.Ordinal)).Select(Plain).FirstOrDefault();
}
