using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine
{
    public Attributes InspectPk1(byte[] bytes)
    {
        if (bytes.Length != 69 || bytes[0]!=1 || bytes[2]!=255 || bytes[1]!=bytes[3]
            || !PokeList1.IsValidHeader(bytes,1) || !bytes.AsSpan(47,11).Contains((byte)0x50)
            || !bytes.AsSpan(58,11).Contains((byte)0x50))
            throw new InvalidDataException("Expected a 69-byte international .pk1 single-entry list with terminated names.");
        var p=PokeList1.ReadFromSingle(bytes);
        if (!p.Valid || p.Species is 0 or >151 || !PokeList1.WrapSingle(p).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Invalid species or non-round-trippable .pk1 data.");
        return new(p.Species.ToString(), Trainer:p.OriginalTrainerName, TrainerId:p.TID16.ToString("D5"),
            Nickname:p.Nickname, Level:p.CurrentLevel, Shiny:p.IsShiny,
            Moves:[p.Move1.ToString(),p.Move2.ToString(),p.Move3.ToString(),p.Move4.ToString()]);
    }

    public byte[] FramePk1(string format,byte[] bytes)
    {
        byte[] framed=format switch
        {
            "pk1-int" => bytes.ToArray(),
            "gb-rb-int-party-v1" when bytes.Length==67 => [1,bytes[0],255,..bytes.AsSpan(1)],
            "gb-rb-int-box-v1" when bytes.Length==56 => [1,bytes[0],255,..bytes.AsSpan(1,33),..new byte[11],..bytes.AsSpan(34)],
            _=>throw new InvalidDataException("Representation has no verified international .pk1 layout.")
        };
        InspectPk1(framed);
        return framed;
    }

    public (string Stat,int DV,int Experience)[] Training(string format,byte[] bytes)
    {
        if(!Seventh(format) && !Sixth(format) && !Fifth(format) && !Fourth(format) && !Third(format) && format is not ("pk1-int" or "gb-rb-int-party-v1" or "gb-rb-int-box-v1" or "gb2-int-party" or "gb2-int-box"))return [];
        try
        {
            PKM p=Decode(format,bytes);
            return Training(p);
        }
        catch(InvalidDataException){return [];}
    }

    static (string Stat,int DV,int Experience)[] Training(PKM p) => p is PK3 or PK4 or PK5 or PK6 or PK7?
        [("HP",p.IV_HP,p.EV_HP),("Attack",p.IV_ATK,p.EV_ATK),("Defense",p.IV_DEF,p.EV_DEF),
         ("Speed",p.IV_SPE,p.EV_SPE),("Sp. Attack",p.IV_SPA,p.EV_SPA),("Sp. Defense",p.IV_SPD,p.EV_SPD)] :
        [("HP",p.IV_HP,p.EV_HP),("Attack",p.IV_ATK,p.EV_ATK),
                ("Defense",p.IV_DEF,p.EV_DEF),("Speed",p.IV_SPE,p.EV_SPE),("Special",p.IV_SPA,p.EV_SPA)];

    public string SpeciesNameFor(string? species) => ushort.TryParse(species,out var id) && id is >=1 and <=807
        ? SpeciesName.GetSpeciesName(id,2) : species ?? "Unknown";
    public string MoveNameFor(string id) => int.TryParse(id,out var n) && n is >0 and <=728
        ? GameInfo.GetStrings("en").Move[n] : id;
}
