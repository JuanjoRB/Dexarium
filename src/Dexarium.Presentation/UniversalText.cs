using Dexarium.Domain;
using Dexarium.Application;

namespace Dexarium.Presentation;

public static class UniversalText
{
    public const string Consent="I understand this is a custom conversion. I approve the displayed changes and synthetic values, and will keep this Dexarium archive for restoration.";
    public static string Value(UniversalValue value)=>!value.Present?"Not stored by this format":value.Value?.ToString()??"No value";
    public static string Label(string key)=>key switch {
        "PID"=>"Personality number", "TID16"=>"Original Trainer ID", "SID16"=>"Secret trainer ID",
        "OriginalTrainerName"=>"Original Trainer name", "Nickname"=>"Nickname", "EXP"=>"Experience",
        "Version"=>"Origin game", "MetLocation"=>"Encounter location", "MetLevel"=>"Encounter level",
        "Nature"=>"Personality nature", "Gender"=>"Gender", "Ability"=>"Ability", "AbilityNumber"=>"Ability slot",
        _=>key.Replace("IV_","Talent · ").Replace("EV_","Training · ").Replace("_"," ")};
    public static string Comparison(UniversalField field)=>$"{Label(field.Key)}: {Value(field.Before)} → {Value(field.After)}";
    public static bool CanConfirm(TransferPreview plan,bool consent)=>plan.Compatible &&
        (!plan.Universal || consent && plan.Moves.All(m=>m.Resolved) && (plan.Plan?.Ready??true));
    public static string MoveSummary(UniversalMoveReview move)=>
        $"{move.Name} → {move.Result??"Choose below"}"+(move.Resolved && move.Choice==null?" · retained":"");
    public static Dictionary<string,string> SuggestMoves(IEnumerable<UniversalMoveReview> moves,IReadOnlyDictionary<string,string> choices)
    {
        var result=choices.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
        var rows=moves.ToArray();
        var reserved=rows.Where(r=>r.Resolved).Select(r=>ushort.TryParse(r.Choice,out var selected)?selected:r.Original).ToHashSet();
        foreach(var row in rows.Where(r=>!r.Resolved)){
            var candidate=row.Candidates.FirstOrDefault(c=>!reserved.Contains(c.Id));
            if(candidate==null)continue; // Never remove a move or acknowledge unknown history automatically.
            result[row.Key]=candidate.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            reserved.Add(candidate.Id);
        }
        return result;
    }
    public static string[] Paragraphs(string text)
    {
        string[] sections=["Dexarium will keep","The true origin is","To preserve its color","The older games store",
            "The source has no secret","The source format does not record","The generated destination",
            "Dexarium recovered richer","Generation I does not display","This older format cannot store",
            "Dexarium is restoring","You explicitly reviewed","Party battle stats","PC storage does not carry","Stat changes are",
            "Some moves can be used","Its ability changes","The encoded data passed","The result may fail"];
        foreach(var section in sections)text=text.Replace(" "+section,"\n\n"+section,StringComparison.Ordinal);
        return text.Split("\n\n",StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
    }
}
