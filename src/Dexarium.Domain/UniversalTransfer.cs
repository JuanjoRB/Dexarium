namespace Dexarium.Domain;

public record UniversalPayload(TransferPayload Payload,UniversalContext From,UniversalContext To,
    UniversalTrainer Trainer,UniversalField[] Fields,string Engine,string Explanation)
{
    public UniversalDecision[] Decisions {get;init;}=[];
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
        IReadOnlyDictionary<string,string>? decisions=null);
}
