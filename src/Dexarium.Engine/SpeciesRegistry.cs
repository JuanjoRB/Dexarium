using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine : ISpeciesRegistry
{
    static readonly Lazy<NationalSpecies[]> national=new(BuildSpecies);
    public IReadOnlyList<NationalSpecies> SpeciesList=>national.Value;

    static NationalSpecies[] BuildSpecies()
    {
        var strings=GameInfo.GetStrings("en");
        var result=new List<NationalSpecies>();
        foreach(int generation in Registry.Default.Generations.Order())
        {
            // Last National number in each generation, including Let's Go and Hisui.
            var version=generation switch {
                1=>GameVersion.RD,2=>GameVersion.C,3=>GameVersion.E,4=>GameVersion.Pt,
                5=>GameVersion.B2,6=>GameVersion.X,7=>GameVersion.GP,8=>GameVersion.PLA,9=>GameVersion.SL,
                _=>throw new InvalidOperationException("No National range for this generation.")
            };
            int last=version.GetMaxSpeciesID();
            for(ushort id=(ushort)(result.Count+1);id<=last;id++)
            {
                var forms=FormConverter.GetFormList(id,strings.types,strings.forms,EntityContext.Gen9a)
                    .Select((name,index)=>new SpeciesForm(index,string.IsNullOrWhiteSpace(name)?"Standard":name,
                        SpriteKey(id,index,name),HasDistinctGenderAppearance(id,(byte)index)))
                    .Where(f=>!FormInfo.IsBattleOnlyForm(id,(byte)f.Index,9)).ToArray();
                result.Add(new(id,SpeciesName.GetSpeciesName(id,2),generation,forms));
            }
        }
        return result.ToArray();
    }

    static bool HasDistinctGenderAppearance(ushort species,byte form)
    {
        var display=default(PokeDexEntry9a);
        return display.GetDisplayGender(Gender.Male,species,form)==DisplayGender9a.Male
            && display.GetDisplayGender(Gender.Female,species,form)==DisplayGender9a.Female;
    }

    static string? SpriteKey(int id,int index,string name)
    {
        if(index==0)return id==201?"a":null;
        return SpriteNames.Canonical(id,name,visualAliases:false);
    }

    public bool IsEgg(string format,byte[] bytes)=>
        Seventh(format)?ReadSeventh(format,bytes).IsEgg:Sixth(format)?ReadSixth(format,bytes).IsEgg:Fifth(format)?ReadFifth(format,bytes).IsEgg:Fourth(format)?ReadFourth(format,bytes).IsEgg:Third(format)?ReadThird(format,bytes).IsEgg:format is "gb2-int-party" or "gb2-int-box" && bytes is [0xFD,..];

    // Older archives stored Unown's letter only in its DVs.
    public string? StoredForm(string format,byte[] bytes)
    {
        if(Fourth(format) || Fifth(format) || Sixth(format) || Seventh(format))
        {
            var pk=Decode(format,bytes);
            return FourthForm(pk);
        }
        if(Third(format))
        {
            var p=ReadThird(format,bytes);
            return p.Species==201?SpriteNames.Canonical(201,SpeciesList[200].Forms[p.Form].Name):null;
        }
        if(format is not ("gb2-int-party" or "gb2-int-box") || bytes.Length==0 || bytes[0]!=201)return null;
        try {return SpriteNames.Canonical(201,SpeciesList[200].Forms[Second(format,bytes).Form].Name);}
        catch(InvalidDataException){return null;}
    }
}
