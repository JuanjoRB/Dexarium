using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine : IDsCodec
{
    internal static bool Fourth(string f)=>f is "ds-party" or "ds-box" or "pk4" or "ek4";
    internal static PK4 ReadFourth(string format,byte[] bytes)
    {
        if(!Fourth(format) || bytes.Length is not (136 or 236) ||
           format=="ds-party" && bytes.Length!=236 || format=="ds-box" && bytes.Length!=136)
            throw new InvalidDataException("Expected a Generation IV PC or party record.");
        var clear=bytes.ToArray();
        if(format!="pk4")PokeCrypto.Decrypt45(clear);
        if(format is "pk4" or "ek4" && PKHeX.Core.EntityFormat.GetFormat(clear)==EntityFormatDetected.FormatPK5)
            throw new InvalidDataException("Use the Generation V file extension for a PK5.");
        var p=new PK4(clear);
        if(!p.Valid || !p.ChecksumValid || p.Sanity!=0 || p.Species is 0 or >493 ||
            !WriteFourth(format,p,bytes.Length).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Invalid Generation IV Pokémon or checksum.");
        return p;
    }

    static byte[] WriteFourth(string format,PK4 p,int length)
    {
        p.RefreshChecksum();
        var data=new byte[length];
        if(length==136)p.WriteDecryptedDataStored(data);else p.WriteDecryptedDataParty(data);
        if(format!="pk4")PokeCrypto.Encrypt45(data);
        return data;
    }

    public Attributes InspectFourth(string format,byte[] data)=>Observe(ReadFourth(format,data));
    public byte[] ExportFourth(string format,byte[] data,bool encrypted=false)=>WriteFourth(encrypted?"ek4":"pk4",ReadFourth(format,data),data.Length);
    internal static Monster FourthMember(PK4 p,int box,int slot)=>new(p.Species,SpeciesName.GetSpeciesName(p.Species,2),
        p.Nickname,box,slot,Observe(p).Form,p.IsShiny){Observations=Observe(p),Training=Training(p),IsEgg=p.IsEgg};
    internal static bool Linked(PKM p)=>p switch {
        PK7 seven=>seven.Species is 646 or 800 && seven.Form!=0,
        PK6 six=>six.Species==646 && six.Form!=0,
        PK5 five=>ItemStorage4.Mail.Contains((ushort)five.HeldItem) || five.Species==646 && five.Form!=0,
        PK3 third=>ThirdMail(third),
        PK4 ds=>ItemStorage4.Mail.Contains((ushort)p.HeldItem) || ds.BallCapsuleIndex!=0 || ds.Seals.ContainsAnyExcept((byte)0),
        _=>false
    };

    static string? FourthForm(PKM p)
    {
        if(p.Form==0)return p.Species==201?"a":null;
        var strings=GameInfo.GetStrings("en");
        var forms=FormConverter.GetFormList(p.Species,strings.types,strings.forms,p.Context);
        string? name=forms.ElementAtOrDefault(p.Form);
        return string.IsNullOrWhiteSpace(name)?p.Form.ToString():SpriteNames.Canonical(p.Species,name,visualAliases:false);

    }

    public TransferPayload PrepareFourth(Dexarium.Domain.EntityFormat source,byte[] bytes,string destination,bool party)
    {
        SAV4 target=destination switch {
            "ds-dp"=>new SAV4DP(),"ds-pt"=>new SAV4Pt(),"ds-hgss"=>new SAV4HGSS(),
            _=>throw new InvalidDataException("Choose a supported Generation IV game.")
        };
        PK4 p;
        string warning;
        if(source.Generation==3)
        {
            var original=ReadThird(source.Id,bytes);
            if(original.IsEgg || Linked(original) || original.Moves.Any(m=>m>354 || m is 15 or 19 or 57 or 70 or 127 or 148 or 249 or 291))
                throw new InvalidDataException("Hatch Eggs and remove Mail or Generation III HM moves before migration.");
            p=original.ConvertToPK4();
            if(original.HeldItem!=0 && p.HeldItem==0 || p.Species!=original.Species || p.PID!=original.PID ||
               p.ID32!=original.ID32 || !p.Moves.SequenceEqual(original.Moves))
                throw new InvalidDataException("Migration would lose an item, move or identity field.");
            warning="One-way archive conversion · Uses PKHeX Pal Park data, not an in-game six-Pokémon migration. "+
                "Met date, location, level, friendship, PP and text may change. The original stays archived.";
        }
        else if(source.Generation==4)
        {
            p=ReadFourth(source.Id,bytes);
            warning="Generation IV archive transfer.";
        }
        else throw new InvalidDataException("No verified route to Generation IV.");
        if(p.IsEgg || Linked(p) || p.Moves.Any(m=>m>467) || p.HeldItem!=0 && !target.HeldItems.Contains((ushort)p.HeldItem))
            throw new InvalidDataException("Check Eggs, Mail, seals, held items and moves before transfer.");
        CheckFourthForm(target,p);
        if(party && bytes.Length!=236)p.ResetPartyStats();
        var format=party?"ds-party":"ds-box";
        var raw=WriteFourth(format,p,party?236:136);
        var check=ReadFourth(format,raw);
        if(!check.Data[..136].SequenceEqual(p.Data[..136]))throw new InvalidDataException("Conversion verification failed.");
        return new(new(format,4),raw,Observe(check),warning+(party?" Party stats are initialized for boxed arrivals.":" Party-only data stays archived."));
    }

    internal static void CheckFourthForm(SAV4 target,PK4 p)
    {
        if(!target.Personal.IsPresentInGame(p.Species,p.Form) || p.Species==172 && p.Form!=0 ||
            FormInfo.IsBattleOnlyForm(p.Species,p.Form,4) || p.Species==493 && p.Form!=FormItem.GetFormArceus(p.HeldItem,4) ||
            p.Species==492 && p.Form!=0 || p.Species==487 && (p.Form==1)!=(p.HeldItem==112))
            throw new InvalidDataException("This form cannot be safely stored in the destination game.");
    }
}
