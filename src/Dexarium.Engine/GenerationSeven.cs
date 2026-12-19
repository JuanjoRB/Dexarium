using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine : ISeventhCodec
{
    internal static bool Seventh(string f)=>f is "3ds7-party" or "3ds7-box" or "pk7" or "ek7";

    internal static PK7 ReadSeventh(string format,byte[] bytes)
    {
        if(!Seventh(format) || bytes.Length is not (232 or 260) ||
            format=="3ds7-party" && bytes.Length!=260 || format=="3ds7-box" && bytes.Length!=232)
            throw new InvalidDataException("Expected a Generation VII party or PC record.");
        var clear=bytes.ToArray();
        if(format!="pk7")PokeCrypto.Decrypt67(clear);
        if((format is "pk7" or "ek7") && PKHeX.Core.EntityFormat.GetFormat(clear) is not (EntityFormatDetected.FormatPK7 or EntityFormatDetected.Format6or7))
            throw new InvalidDataException("Incompatible Pokémon format.");
        // Save slots already specify both generation and encryption. Copy the decrypted
        // record directly so nickname/trainer padding cannot trigger a second decryption.
        var p=new PK7();
        clear.AsSpan().CopyTo(p.Data);
        InvalidDataException InvalidRecord(string message)
        {
            var error=new InvalidDataException(message);
            error.Data["PK7 species"]=(int)p.Species;
            error.Data["PK7 checksum valid"]=p.ChecksumValid;
            error.Data["PK7 sanity"]=(int)p.Sanity;
            error.Data["PK7 record bytes"]=bytes.Length;
            error.Data["PK7 raw all zero"]=!bytes.AsSpan().ContainsAnyExcept((byte)0);
            error.Data["PK7 decrypted all zero"]=!clear.AsSpan().ContainsAnyExcept((byte)0);
            return error;
        }
        if(!p.ChecksumValid || p.Sanity!=0)throw InvalidRecord("Invalid PK7 checksum or sanity.");
        if(p.Species is 0 or >807)throw InvalidRecord("Invalid PK7 species.");
        if(p.Version is GameVersion.GO or >GameVersion.C || p.Moves.Any(m=>m>728))throw InvalidRecord("Incompatible PK7 game or move.");
        if(!WriteSeventh(format,p,bytes.Length).AsSpan().SequenceEqual(bytes))
            throw InvalidRecord("PK7 serialization changed record bytes.");
        return p;
    }

    static byte[] WriteSeventh(string format,PK7 p,int length)
    {
        p.RefreshChecksum();
        var data=new byte[length];
        if(length==232)p.WriteDecryptedDataStored(data);else p.WriteDecryptedDataParty(data);
        if(format!="pk7")PokeCrypto.Encrypt67(data);
        return data;
    }

    public Attributes InspectSeventh(string format,byte[] data)=>Observe(ReadSeventh(format,data));
    public byte[] ExportSeventh(string format,byte[] data,bool encrypted)=>
        WriteSeventh(encrypted?"ek7":"pk7",ReadSeventh(format,data),data.Length);
    internal static Monster SeventhMember(PK7 p,int box,int slot)=>new(p.Species,SpeciesName.GetSpeciesName(p.Species,2),
        p.Nickname,box,slot,Observe(p).Form,p.IsShiny){Observations=Observe(p),Training=Training(p),IsEgg=p.IsEgg};

    internal static void CheckSeventh(SAV7 target,PK7 p,bool storedItems=false)
    {
        if(p.IsEgg || Linked(p) || p.Species>target.MaxSpeciesID ||
           p.Moves.Concat(p.RelearnMoves).Any(m=>m>target.MaxMoveID || MoveInfo.IsMoveZ(m)) ||
           p.HeldItem!=0 && (!target.HeldItems.Contains((ushort)p.HeldItem) ||
           !storedItems && ItemStorage7USUM.ZCrystalHeld.Contains((ushort)p.HeldItem)))
            throw new InvalidDataException(storedItems?"Check species, moves, Eggs, fusion links and unsupported held items for this game.":
                "Check the species and moves. Hatch Eggs, separate fusions and remove Z-Crystals or incompatible items.");
        if(!target.Personal.IsPresentInGame(p.Species,p.Form) ||
           FormInfo.IsBattleOnlyForm(p.Species,p.Form,7) || FormInfo.IsTotemForm(p.Species,p.Form) ||
           p.Species==492 && p.Form!=0 || p.Species==487 && (p.Form==1)!=(p.HeldItem==112) ||
           p.Species==493 && p.Form!=FormItem.GetFormArceus(p.HeldItem,7) ||
           p.Species==649 && p.Form!=FormItem.GetFormGenesect(p.HeldItem) ||
           p.Species==773 && p.Form!=FormItem.GetFormSilvally(p.HeldItem))
            throw new InvalidDataException("This form is temporary, Totem-sized or incompatible with the destination.");
    }

    static PK7 ConvertConsole(PKM old,string? game,int? language)
    {
        var version=(old.Format,game) switch {
            (1,"Red")=>GameVersion.RD,(1,"Blue")=>GameVersion.BU,(1,"Yellow")=>GameVersion.YW,
            (2,"Gold")=>GameVersion.GD,(2,"Silver")=>GameVersion.SI,(2,"Crystal")=>GameVersion.C,
            _=>throw new InvalidDataException("Label the exact original Virtual Console game in Saves first.")
        };
        if(language is not (2 or 3 or 4 or 5 or 7))
            throw new InvalidDataException("Confirm the international Virtual Console release and its language.");
        if(old.IsEgg || old is PK2 {HeldItem:not 0} || old.Moves.Any(m=>m>(old.Format==1?165:251)) ||
           old.Species==151 && (old.TID16!=22796 || old.OriginalTrainerName!="GF") ||
           old.Species==251 && (old.CurrentLevel<30 || version!=GameVersion.C) ||
           old.Species is 172 or 173 or 174 or 236 or 238 or 239 or 240 && old.Moves.Contains((ushort)Move.DizzyPunch))
            throw new InvalidDataException("Check Virtual Console events, moves and species. Remove held items and hatch Eggs first.");
        var p=old is PK1 one?one.ConvertToPK7(version,language.Value):((PK2)old).ConvertToPK7(version,language.Value);
        if(p.Version!=version || p.Language!=language || p.MetLocation!=(old.Format==1?Locations.Transfer1:Locations.Transfer2) ||
           p.Nature!=Experience.GetNatureVC(old.EXP) || p.SID16!=0 ||
           (old.Format==1?!TransporterLogic.IsHiddenDisallowedVC1(old.Species):!TransporterLogic.IsHiddenDisallowedVC2(old.Species)) && p.AbilityNumber!=4 ||
           new[]{p.IV_HP,p.IV_ATK,p.IV_DEF,p.IV_SPA,p.IV_SPD,p.IV_SPE}.Count(i=>i==31)<3)
            throw new InvalidDataException("PKHeX could not verify the Virtual Console conversion.");
        return p;
    }

    public TransferPayload PrepareSeventh(Dexarium.Domain.EntityFormat source,byte[] bytes,byte[] destination,bool party,int? vcLanguage=null)
    {
        var target=AlolaSave.Parse(destination);
        var old=Decode(source.Id,bytes.ToArray());
        if(old.Format!=source.Generation || old.IsEgg || Linked(old))
            throw new InvalidDataException("Unsupported source, Egg or linked Pokémon.");
        PK7 p;
        string warning;
        if(old is PK7 seven)
        {
            p=seven;
            warning="Alola · handler, friendship and memories may change.";
        }
        else if(old is PK6 six)
        {
            if(six.HeldItem!=0 || six.Species==25 && six.Form!=0)
                throw new InvalidDataException("Remove the held item first. Cosplay Pikachu cannot migrate.");
            CheckSixth(new SAV6AO(),six);
            p=six.ConvertToPK7();
            if(p.ID32!=old.ID32 || p.PID!=old.PID || p.EncryptionConstant!=old.EncryptionConstant ||
                p.Version!=old.Version || p.Form!=old.Form)
                throw new InvalidDataException("Generation VI identity changed during conversion.");
            warning="One-way Gen VI archive conversion · training, markings, memories and handler data may change.";
        }
        else if(old is PK1 or PK2)
        {
            p=ConvertConsole(old,source.Game,vcLanguage);
            warning=$"User-confirmed Virtual Console {source.Game} ({(LanguageID)p.Language}) · one-way archive conversion, no Poké Transporter session. New PID, IVs, ability, nature and met data. {p.Nature} · {Observe(p).Ability} · IVs {p.IV_HP}/{p.IV_ATK}/{p.IV_DEF}/{p.IV_SPA}/{p.IV_SPD}/{p.IV_SPE}.";
        }
        else throw new InvalidDataException("This generation has no direct Alola route.");
        CheckSeventh(target,p);
        p.UpdateHandler(target);
        if(party && bytes.Length!=260)p.ResetPartyStats();
        var format=party?"3ds7-party":"3ds7-box";
        var raw=WriteSeventh(format,p,party?260:232);
        var check=ReadSeventh(format,raw);
        if(!check.Data[..232].SequenceEqual(p.Data[..232]) || check.Species!=old.Species ||
           check.TID16!=old.TID16 || check.EXP!=old.EXP || check.IsShiny!=old.IsShiny ||
           !check.Moves.SequenceEqual(old.Moves) || check.OriginalTrainerName!=old.OriginalTrainerName ||
           check.Nickname!=old.Nickname && (old.IsNicknamed || !check.Nickname.Equals(old.Nickname,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Conversion changed identity, names, shiny status or moves.");
        return new(new(format,7),raw,Observe(check),warning);
    }
}
