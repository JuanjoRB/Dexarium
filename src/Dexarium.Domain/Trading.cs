namespace Dexarium.Domain;

// Only the information required to replay registration when a traded Pokémon later leaves.
public sealed record TradeDex(ushort Species,byte Form,byte Gender,int Language,bool Shiny,uint Personality)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public uint? Constant {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public byte? OriginVersion {get;init;}
}
public record TradeEvolution(ushort Species,bool Consume=false,string? Reason=null);
public record TradeResult(TransferPayload Payload,TradeDex Received,TradeDex Final);
public interface ITradeEngine
{
    TradeResult Receive(EntityFormat source,byte[] data,EntityFormat partner,byte[] other,Original destination);
}
public interface ITradeWriter : ITransferStorage
{
    byte[] Register(byte[] working,TradeDex[] entries);
}
