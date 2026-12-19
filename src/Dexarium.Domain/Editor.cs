namespace Dexarium.Domain;

public record EditOption(int Value,string Label,string? Detail=null)
{
    public override string ToString()=>Label;
}
public record EditField(string Group,string Key,string Label,string Value,int? Max=null,int Min=0,
    EditOption[]? Options=null);
public record EditorSheet(Attributes Details,EditField[] Fields,(string Name,int Value)[] Stats,int HpDV);
public interface IEntityEditor
{
    EditorSheet InspectEntity(string format,byte[] raw,bool crystal);
    byte[] EditEntity(string format,byte[] raw,bool crystal,IReadOnlyDictionary<string,string> changes);
    RepairResult CompareEdit(string format,byte[] baseline,byte[] result);
}

public sealed partial record CollectionData
{
    public const string WorkingEdit="Edit working Pokémon", WorkingUndo="Undo working edit";
    public static bool IsWorkingEdit(PokemonHistory h)=>h.Action is WorkingEdit or WorkingUndo;
    public Guid WorkingVersion(Guid location,Guid baseline)=>
        History.LastOrDefault(h=>h.To==location && IsWorkingEdit(h))?.RepresentationId??baseline;
}
