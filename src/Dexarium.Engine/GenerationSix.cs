using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine : ISixthCodec
{
    internal static bool Sixth(string f)=>f is "3ds-party" or "3ds-box" or "pk6" or "ek6";

    internal static PK6 ReadSixth(string format,byte[] bytes)
    {
        if(!Sixth(format) || bytes.Length is not (232 or 260) ||
            format=="3ds-party" && bytes.Length!=260 || format=="3ds-box" && bytes.Length!=232)
            throw new InvalidDataException("Expected a Generation VI party or PC record.");
        var clear=bytes.ToArray();
        if(format!="pk6")PokeCrypto.Decrypt67(clear);
        if((format is "pk6" or "ek6") && PKHeX.Core.EntityFormat.GetFormat(clear) is not (EntityFormatDetected.FormatPK6 or EntityFormatDetected.Format6or7))
            throw new InvalidDataException("Incompatible Pokémon format.");
        // Save slots already specify both generation and encryption. Copy the decrypted
        // record directly so nickname/trainer padding cannot trigger a second decryption.
        var p=new PK6();
        clear.AsSpan().CopyTo(p.Data);
        InvalidDataException InvalidRecord(string message)
        {
            var error=new InvalidDataException(message);
            error.Data["PK6 species"]=(int)p.Species;
            error.Data["PK6 checksum valid"]=p.ChecksumValid;
            error.Data["PK6 sanity"]=(int)p.Sanity;
            error.Data["PK6 record bytes"]=bytes.Length;
            error.Data["PK6 raw all zero"]=!bytes.AsSpan().ContainsAnyExcept((byte)0);
            error.Data["PK6 decrypted all zero"]=!clear.AsSpan().ContainsAnyExcept((byte)0);
            return error;
        }
        if(!p.ChecksumValid || p.Sanity!=0)throw InvalidRecord("Invalid PK6 checksum or sanity.");
        if(p.Species is 0 or >721)throw InvalidRecord("Invalid PK6 species.");
        if(p.Version>GameVersion.OR || p.Moves.Any(m=>m>621))throw InvalidRecord("Incompatible PK6 game or move.");
        if(!WriteSixth(format,p,bytes.Length).AsSpan().SequenceEqual(bytes))
            throw InvalidRecord("PK6 serialization changed record bytes.");
        return p;
    }

    static byte[] WriteSixth(string format,PK6 p,int length)
    {
        p.RefreshChecksum();
        var data=new byte[length];
        if(length==232)p.WriteDecryptedDataStored(data);else p.WriteDecryptedDataParty(data);
        if(format!="pk6")PokeCrypto.Encrypt67(data);
        return data;
    }

    public Attributes InspectSixth(string format,byte[] data)=>Observe(ReadSixth(format,data));
    public byte[] ExportSixth(string format,byte[] data,bool encrypted)=>
        WriteSixth(encrypted?"ek6":"pk6",ReadSixth(format,data),data.Length);
    internal static Monster SixthMember(PK6 p,int box,int slot)=>new(p.Species,SpeciesName.GetSpeciesName(p.Species,2),
        p.Nickname,box,slot,Observe(p).Form,p.IsShiny){Observations=Observe(p),Training=Training(p),IsEgg=p.IsEgg};

    internal static void CheckSixth(SAV6 target,PK6 p)
    {
        if(p.IsEgg || Linked(p) || p.Moves.Concat(p.RelearnMoves).Any(m=>m>target.MaxMoveID) ||
            p.HeldItem!=0 && !target.HeldItems.Contains((ushort)p.HeldItem))
            throw new InvalidDataException("Check Eggs, linked Pokémon, moves and held items for this game.");
        if(!target.Personal.IsPresentInGame(p.Species,p.Form) || FormInfo.IsBattleOnlyForm(p.Species,p.Form,6) ||
           target is SAV6XY && (p.Species is 25 or 720 && p.Form!=0 || p.HeldItem>target.MaxItemID) ||
           p.Species==492 && p.Form!=0 || p.Species==487 && (p.Form==1)!=(p.HeldItem==112) ||
           p.Species==493 && p.Form!=FormItem.GetFormArceus(p.HeldItem,6) ||
           p.Species==649 && p.Form!=FormItem.GetFormGenesect(p.HeldItem))
            throw new InvalidDataException("Temporary or incompatible form or held item for this game.");
    }

    public TransferPayload PrepareSixth(Dexarium.Domain.EntityFormat source,byte[] bytes,byte[] destination,bool party)
    {
        var target=KalosSave.Parse(destination);
        PK6 p;
        string warning;
        if(source.Generation==5)
        {
            var old=ReadFifth(source.Id,bytes);
            if(old.Moves.Any(m=>m>559) || old.IsEgg || Linked(old) || old.HeldItem!=0 || old.Species==172 && old.Form!=0)
                throw new InvalidDataException("Hatch Eggs, remove held items and separate fused Pokémon before migration.");
            p=old.ConvertToPK6();
            if(p.Species!=old.Species || p.ID32!=old.ID32 || p.EXP!=old.EXP || p.IsShiny!=old.IsShiny ||
                !p.Moves.SequenceEqual(old.Moves) || p.Form!=old.Form || p.Version!=old.Version ||
                p.Nickname!=old.Nickname && (old.IsNicknamed || !old.Nickname.Equals(p.Nickname,StringComparison.OrdinalIgnoreCase)) ||
                p.OriginalTrainerName!=old.OriginalTrainerName)
                throw new InvalidDataException("Migration would change identity, names, form or moves.");
            warning=(p.Nickname==old.Nickname?"":$"Default name {old.Nickname} → {p.Nickname}. ")+"One-way PKHeX archive conversion. Text encoding, PID, ribbons, PP, memories and handler may change. Original retained.";
        }
        else if(source.Generation==6)
        {
            p=ReadSixth(source.Id,bytes);
            warning="Generation VI · destination handler, memories and friendship may change.";
        }
        else throw new InvalidDataException("Only Generation V or VI can enter this save.");
        CheckSixth(target,p);
        p.UpdateHandler(target);
        if(party && bytes.Length!=260)p.ResetPartyStats();
        var format=party?"3ds-party":"3ds-box";
        var raw=WriteSixth(format,p,party?260:232);
        var check=ReadSixth(format,raw);
        if(!check.Data[..232].SequenceEqual(p.Data[..232]))throw new InvalidDataException("Generation VI conversion mismatch.");
        return new(new(format,6),raw,Observe(check),warning);
    }
}
