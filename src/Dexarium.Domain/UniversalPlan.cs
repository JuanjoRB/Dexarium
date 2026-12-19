using System.Text.Json;

namespace Dexarium.Domain;

public enum CompatibilityKind { Adaptable, Choice, Impossible }
public record CompatibilityIssue(string Key,string Title,CompatibilityKind Kind,string Explanation,bool Resolved=true,
    string? Before=null,string? After=null);
public record UniversalBagOption(bool Enabled,string Reason);
// Historical value is evidence. State describes custody, not another inventory.
public record UniversalItemCustody(int Schema,string Token,Guid AcquiredRepresentation,int HistoricalValue,int HistoricalGeneration,
    string Name,string State,int AttachedValue=0,int AttachedGeneration=0);
public record UniversalItemPlan(UniversalItemCustody[] Custody,int DestinationValue,string DestinationName,string Explanation,UniversalBagOption Bag);
public record UniversalPlan(CompatibilityIssue[] Issues,UniversalMoveReview[] Moves,UniversalDecision[] Decisions,UniversalItemPlan? Item)
{
    public bool Ready=>Issues.All(i=>i.Kind!=CompatibilityKind.Impossible && i.Resolved) && Moves.All(m=>m.Resolved);
}
public sealed class UniversalPlanRequired(UniversalPlan plan):InvalidOperationException(
    string.Join(" ",plan.Issues.Where(i=>i.Kind==CompatibilityKind.Impossible || !i.Resolved).Select(i=>i.Explanation)))
{
    public UniversalPlan Plan {get;}=plan;
}

public static class UniversalItems
{
    public const string Key="itemCustody";
    public static UniversalItemCustody[] Read(UniversalContext context)
    {
        if(context.Additional?.TryGetValue(Key,out var json)!=true)return [];
        UniversalItemCustody[] entries;
        try{entries=json.Deserialize<UniversalItemCustody[]>()??throw new InvalidDataException("Missing item custody.");}
        catch(JsonException ex){throw new InvalidDataException("Invalid item custody metadata.",ex);}
        if(entries.Any(e=>e==null || e.Schema!=1 || e.Token is not {Length:64} || !e.Token.All(char.IsAsciiHexDigitUpper) ||
            e.AcquiredRepresentation==Guid.Empty || e.HistoricalValue<=0 || e.HistoricalGeneration is <2 or >7 ||
            string.IsNullOrWhiteSpace(e.Name) || e.State is not ("Attached" or "MetadataOnly" or "BagDeposited" or "Unknown") ||
            (e.State=="Attached"?(e.AttachedValue<=0 || e.AttachedGeneration is <2 or >7):(e.AttachedValue!=0 || e.AttachedGeneration!=0))) ||
            entries.Select(e=>e.Token).Distinct().Count()!=entries.Length || entries.Count(e=>e.State=="Attached")>1)
            throw new InvalidDataException("Unsupported or inconsistent item custody. Keep the archive; no item can be restored safely.");
        return entries;
    }
}
