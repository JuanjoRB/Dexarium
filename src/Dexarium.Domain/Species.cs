namespace Dexarium.Domain;

public record SpeciesForm(int Index,string Name,string? SpriteKey,bool HasDistinctGenderAppearance=false);
public record NationalSpecies(int Number,string Name,int Generation,SpeciesForm[] Forms);
public interface ISpeciesRegistry
{
    IReadOnlyList<NationalSpecies> SpeciesList {get;}
    bool IsEgg(string format,byte[] bytes);
    string? StoredForm(string format,byte[] bytes);
}
