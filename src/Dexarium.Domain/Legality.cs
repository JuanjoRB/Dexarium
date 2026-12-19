namespace Dexarium.Domain;

public enum LegalityStatus { Unavailable, Legal, Fishy, Illegal }
public sealed record LegalityIssue(LegalityStatus Status,string Message,string? Detail=null);
public sealed record LegalityResult(LegalityStatus Status,IReadOnlyList<LegalityIssue> Issues)
{
    public string FirstIssue=>Issues.FirstOrDefault()?.Message??"No issues found";
    public static LegalityResult Unavailable(string reason)=>
        new(LegalityStatus.Unavailable,Array.AsReadOnly(new[]{new LegalityIssue(LegalityStatus.Unavailable,reason)}));
}
public sealed record LegalityEntry(Monster Member,SourceSlot Location,LegalityResult Result);
public interface ILegalityEngine
{
    LegalityResult CheckLegality(string format,byte[] bytes);
}
public interface ILegalitySource
{
    IEnumerable<(Monster Member,string Format,byte[] Bytes)> ReadAll(byte[] data,Analysis report)
        =>report.Pokemon.Select(m=>{var slot=ReadSlot(data,report,m);return (m,slot.Format,slot.Bytes);});
    (string Format,byte[] Bytes) ReadSlot(byte[] data,Analysis report,Monster member);
}
