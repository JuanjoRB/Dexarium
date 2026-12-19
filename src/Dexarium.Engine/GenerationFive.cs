using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine : IUnovaCodec
{
    internal static bool Fifth(string f)=>f is "ds5-party" or "ds5-box" or "pk5" or "ek5";

    internal static PK5 ReadFifth(string format,byte[] bytes)
    {
        if(!Fifth(format) || bytes.Length is not (136 or 220) ||
           format=="ds5-party" && bytes.Length!=220 || format=="ds5-box" && bytes.Length!=136)
            throw new InvalidDataException("Expected a Generation V PC or party record.");
        var clear=bytes.ToArray();
        if(format!="pk5")PokeCrypto.Decrypt45(clear);
        if(format is "pk5" or "ek5" && PKHeX.Core.EntityFormat.GetFormat(clear)!=EntityFormatDetected.FormatPK5)
            throw new InvalidDataException("The file is not a verified Generation V record.");
        // Save slots are already explicitly decrypted. Preserve their padding
        // without allowing the entity constructor to guess encryption again.
        var p=new PK5();
        clear.AsSpan().CopyTo(p.Data);
        InvalidDataException InvalidRecord(string message)
        {
            var error=new InvalidDataException(message);
            error.Data["PK5 species"]=(int)p.Species;
            error.Data["PK5 checksum valid"]=p.ChecksumValid;
            error.Data["PK5 sanity"]=(int)p.Sanity;
            error.Data["PK5 record bytes"]=bytes.Length;
            error.Data["PK5 raw all zero"]=!bytes.AsSpan().ContainsAnyExcept((byte)0);
            error.Data["PK5 decrypted all zero"]=!clear.AsSpan().ContainsAnyExcept((byte)0);
            return error;
        }
        if(!p.ChecksumValid || p.Sanity!=0)throw InvalidRecord("Invalid PK5 checksum or sanity.");
        if(p.Species is 0 or >649)throw InvalidRecord("Invalid PK5 species.");
        if(!p.Valid)throw InvalidRecord("Invalid PK5 validity flags.");
        if(!WriteFifth(format,p,bytes.Length).AsSpan().SequenceEqual(bytes))
            throw InvalidRecord("PK5 serialization changed record bytes.");
        return p;
    }

    static byte[] WriteFifth(string format,PK5 p,int length)
    {
        p.RefreshChecksum();
        var data=new byte[length];
        if(length==136)p.WriteDecryptedDataStored(data);else p.WriteDecryptedDataParty(data);
        if(format!="pk5")PokeCrypto.Encrypt45(data);
        return data;
    }

    public Attributes InspectFifth(string format,byte[] data)=>Observe(ReadFifth(format,data));
    public byte[] ExportFifth(string format,byte[] data,bool encrypted=false)=>
        WriteFifth(encrypted?"ek5":"pk5",ReadFifth(format,data),data.Length);

    internal static Monster FifthMember(PK5 p,int box,int slot)=>new(p.Species,SpeciesName.GetSpeciesName(p.Species,2),
        p.Nickname,box,slot,Observe(p).Form,p.IsShiny){Observations=Observe(p),Training=Training(p),IsEgg=p.IsEgg};

    internal static void CheckFifth(SAV5 target,PK5 p)
    {
        if(p.IsEgg || Linked(p) || p.Moves.Any(m=>m>559) ||
            p.HeldItem!=0 && !target.HeldItems.Contains((ushort)p.HeldItem))
            throw new InvalidDataException("Check Eggs, Mail, moves and held items before transfer.");
        if(!target.Personal.IsPresentInGame(p.Species,p.Form) || FormInfo.IsBattleOnlyForm(p.Species,p.Form,5) ||
           p.Species is 172 or 492 or 646 && p.Form!=0 ||
           p.Species==487 && (p.Form==1)!=(p.HeldItem==112) ||
           p.Species==493 && p.Form!=FormItem.GetFormArceus(p.HeldItem,5) ||
           p.Species==649 && p.Form!=FormItem.GetFormGenesect(p.HeldItem))
            throw new InvalidDataException("This form is incompatible with the destination or requires linked game data.");
    }

    public TransferPayload PrepareFifth(Dexarium.Domain.EntityFormat source,byte[] bytes,string destination,bool party)
    {
        SAV5 target=destination switch {
            "ds-black" or "ds-white"=>new SAV5BW(),
            "ds-black2" or "ds-white2"=>new SAV5B2W2(),
            _=>throw new InvalidDataException("Choose a Generation V destination.")
        };
        PK5 p;
        string warning;
        if(source.Generation==4)
        {
            var prior=ReadFourth(source.Id,bytes);
            if(prior.IsEgg || Linked(prior) || prior.HeldItem!=0 || prior.Species==172 && prior.Form!=0)
                throw new InvalidDataException("Hatch Eggs and remove items, Mail and seals first. Spiky-eared Pichu cannot migrate.");
            CheckFourthForm(new SAV4HGSS(),prior);
            if(prior.Moves.Any(m=>m>467 || (Move)m is Move.Cut or Move.Fly or Move.Surf or Move.Strength
                or Move.Waterfall or Move.RockSmash or Move.RockClimb or Move.Defog or Move.Whirlpool))
                throw new InvalidDataException("Remove Generation IV HM moves first to prevent move loss.");
            p=prior.ConvertToPK5();
            if(prior.Ability!=p.Ability || prior.Species!=p.Species || prior.Form!=p.Form || prior.PID!=p.PID || prior.ID32!=p.ID32 ||
               prior.EXP!=p.EXP || prior.Nature!=p.Nature || prior.IsShiny!=p.IsShiny ||
               !prior.Moves.SequenceEqual(p.Moves) || prior.OriginalTrainerName!=p.OriginalTrainerName ||
               !Training(prior).SequenceEqual(Training(p)))
                throw new InvalidDataException("Poké Transfer would change protected attributes.");
            warning="One-way PKHeX archive conversion. This moves one Pokémon without the in-game Poké Transfer minigame. "+
                $"New encounter data · Lv. {p.MetLevel} · {p.MetDate:yyyy-MM-dd}. Friendship, text and PP may change. Original PK4 retained.";
        }
        else if(source.Generation==5)
        {
            p=ReadFifth(source.Id,bytes);
            warning="Generation V archive transfer.";
        }
        else throw new InvalidDataException("No direct transfer route to Generation V.");
        CheckFifth(target,p);
        if(party && bytes.Length!=220)p.ResetPartyStats();
        var format=party?"ds5-party":"ds5-box";
        var raw=WriteFifth(format,p,party?220:136);
        var check=ReadFifth(format,raw);
        if(!check.Data[..136].SequenceEqual(p.Data[..136]))throw new InvalidDataException("Transfer verification failed.");
        return new(new(format,5),raw,Observe(check),warning+(party?" Party stats initialized for new party records.":" Party-only data stays archived."));
    }
}
