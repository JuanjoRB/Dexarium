using Dexarium.Application;
using Dexarium.Domain;

namespace Dexarium.Presentation;

public record TransferDetail(string Key,string Title,string Group,string Before,string After,string Reason,string Preservation,bool Technical);
public record TransferMoveRow(string Before,string After,int Slot);
public static class TransferDetails
{
    public static TransferMoveRow[] Moves(TransferPreview plan,IReadOnlyList<string> current,Func<string,string> name)
    {
        var rows=new List<TransferMoveRow>();
        for(int i=0;i<4;i++){
            var field=plan.Changes.FirstOrDefault(f=>f.Key=="Move"+(i+1));
            string before=field?.Before.Value is {} b && b.ValueKind==System.Text.Json.JsonValueKind.Number && b.TryGetUInt16(out var old)?old.ToString(System.Globalization.CultureInfo.InvariantCulture):current.ElementAtOrDefault(i)??"0";
            string after=field?.After.Value is {} a && a.ValueKind==System.Text.Json.JsonValueKind.Number && a.TryGetUInt16(out var next)?next.ToString(System.Globalization.CultureInfo.InvariantCulture):before;
            if(before=="0" && after=="0")continue;
            rows.Add(new(before=="0"?"No move":name(before),after=="0"?"No move":name(after),i+1));
        }
        return rows.ToArray();
    }
    static readonly Dictionary<string,string> Stats=new(){["HP"]="HP",["ATK"]="Attack",["DEF"]="Defense",["SPE"]="Speed",["SPA"]="Special Attack",["SPD"]="Special Defense"};
    public static TransferDetail[] Rows(IEnumerable<UniversalField> fields,Func<string,UniversalValue,string>? format=null)=>fields.Select(f=>{
        string key=f.Key;string title=TransferWizardText.Field(key);string group="Game-specific values";
        if(title=="Other saved details")title=UniversalText.Label(key);
        string reason="Required by the destination format. Exact game values are available here for reference.";bool technical=true;
        if(key.StartsWith("IV_",StringComparison.Ordinal) || key.StartsWith("EV_",StringComparison.Ordinal)){
            bool training=key.StartsWith("EV_",StringComparison.Ordinal);string stat=Stats.GetValueOrDefault(key[3..],key[3..]);
            title=stat+(training?" training":" natural stat");group=training?"Training":"Natural stats";technical=false;
            reason=training?"Training limits and the way progress is stored differ between games.":"Natural stats must fit this game's scale and linked traits. Values use each game's own scale.";
        }else if(key is "Gender" or "IsShiny"){
            title=key=="Gender"?"Gender":"Shiny color";group="Natural traits";technical=false;
            reason="Color and gender can be linked to natural stats in older games.";
        }else if(key is "Nickname" or "OriginalTrainerName" or "TID16" or "Language"){
            group="Names and Trainer";technical=key=="Language";reason="Matches this game's text or Trainer format. Earlier details stay separate from the receiving Trainer.";
        }else if(key.StartsWith("Move",StringComparison.Ordinal) || key.StartsWith("RelearnMove",StringComparison.Ordinal)){
            group="Moves and learning";technical=key.Contains("PPUps",StringComparison.Ordinal) || key.StartsWith("Relearn",StringComparison.Ordinal);
            reason=key.Contains("_PP",StringComparison.Ordinal)?"Move-use limits differ between games.":"Uses the reviewed move choice or a learning entry supported by this game.";
        }else if(key is "Version" or "MetLocation" or "MetLevel"){
            group="Game history";technical=key!="MetLevel";reason="An older game may not store the true encounter history. Compatibility labels do not describe a real capture.";
        }else if(key is "Nature" or "Ability" or "AbilityNumber"){
            group="Nature and ability";reason="Must match the abilities and linked traits this game can store.";
        }else if(key=="HeldItem"){
            group="Held item";reason="The item must exist in this game; item location is tracked separately from its history.";
        }else if(key=="EXP"){
            group="Training";technical=false;reason="Uses the experience selected for the destination.";
        }
        string Value(UniversalValue v)=>format?.Invoke(key,v)??(!v.Present?"Not recorded by the earlier game":UniversalText.Value(v));
        return new TransferDetail(key,title,group,Value(f.Before),Value(f.After),reason,
            f.Before.Present?"Earlier value saved":"New value for compatibility",technical);
    }).ToArray();
    public static string MoveState(UniversalMoveReview move)=>!move.Resolved?"Decision needed":move.Choice==null?"Unchanged":
        move.Choice=="history"?"Selected · history unverified":"Selected · final approval needed";
    public static bool HasBlocker(TransferPreview? plan)=>plan?.Plan?.Issues.Any(i=>i.Kind==CompatibilityKind.Impossible)==true;
    public static string Progress(TransferStep step,bool ready,int unresolved)=>step switch {
        TransferStep.Destination=>"Choose a destination",
        TransferStep.Prepare when unresolved>0=>$"{unresolved} decision{(unresolved==1?"":"s")} need{(unresolved==1?"s":"")} attention",
        _ when !ready=>"Transfer blocked · review the required checks",
        TransferStep.Review=>"Checks passed · review and give final approval",
        _=>"Checks passed · ready for review"};
}
