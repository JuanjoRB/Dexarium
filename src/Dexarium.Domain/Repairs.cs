namespace Dexarium.Domain;

public enum Repair { Moves, Met, Preserve, Rebuild }
public enum RepairOutcome { Success, Partial, Failure, NoChanges }
public record FieldChange(string Field,string Before,string After);
public record RepairResult(RepairOutcome Outcome,string Message,LegalityResult Before,LegalityResult After,
    IReadOnlyList<FieldChange> Changes,byte[]? Bytes=null,Attributes? Attributes=null);

public interface IRepairEngine
{
    RepairResult PreviewRepair(string format,byte[] bytes,Repair operation);
    LegalityResult Recheck(string format,byte[] bytes);
}
