namespace Dexarium.Domain;

public record UniversalPayload(TransferPayload Payload,UniversalContext From,UniversalContext To,
    UniversalTrainer Trainer,UniversalField[] Fields,string Engine,string Explanation)
{
    public UniversalDecision[] Decisions {get;init;}=[];
    public UniversalMoveReview[] Moves {get;init;}=[];
    public UniversalPlan? Plan {get;init;}
}
public enum UniversalMoveState { Compatible, Absent, NotLearnable, HistoryRequired }
public record UniversalMoveCandidate(ushort Id,string Name,string Type,string Method,string Reason,int Rank);
public record UniversalMoveReview(int Slot,ushort Original,string Name,int PP,int PPUps,
    UniversalMoveState State,string Reason,UniversalMoveCandidate[] Candidates,string? Choice,string? Result,bool Resolved)
{
    public string Key=>"move."+Slot;
}
public sealed class UniversalMovesRequired(UniversalMoveReview[] moves):InvalidOperationException(
    "Review the moves below. Choose replacements or explicitly acknowledge an unverified learning history. Nothing has been changed.")
{
    public UniversalMoveReview[] Moves {get;}=moves;
}
public record UniversalDecision(string Key,UniversalValue Earlier,UniversalValue Current);
public sealed class UniversalChoicesRequired(UniversalDecision[] choices):InvalidOperationException(
    "This Pokémon was edited after conversion. Choose whether to keep each current value or restore its earlier value. Cancelling leaves both saves unchanged.")
{
    public UniversalDecision[] Choices {get;}=choices;
}

public interface IUniversalCodec
{
    UniversalPayload PrepareUniversal(CollectionData graph,Guid source,Metadata destination,byte[] working,bool party,
        IReadOnlyDictionary<string,string>? decisions=null,Original[]? saves=null);
}
