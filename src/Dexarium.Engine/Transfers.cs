using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine
{
    static bool Mail(int item)=>item is 0x9E or >=0xB5 and <=0xBD;
    static Attributes Observe(PKM p)=>new(p.Species.ToString(),Trainer:p.OriginalTrainerName,
        TrainerId:p.TID16.ToString("D5"),Nickname:p.Nickname,Level:p.CurrentLevel,Shiny:p.IsShiny,
        Moves:[p.Move1.ToString(),p.Move2.ToString(),p.Move3.ToString(),p.Move4.ToString()],
        Form:p is PK4 or PK5 or PK6 or PK7?FourthForm(p):p is PK3 && p.Species==201 && p.Form>0?p.Form switch {26=>"exclamation",27=>"question",_=>((char)('a'+p.Form)).ToString()}:null,
        Met:p is PK3 or PK4 or PK5 or PK6 or PK7?$"{p.Version} · Lv. {p.MetLevel}":null,
        Nature:p is PK3 or PK4 or PK5 or PK6 or PK7?p.Nature.ToString():null,
        Ability:p is PK3 or PK4 or PK5 or PK6 or PK7?GameInfo.GetStrings("en").Ability.ElementAtOrDefault(p.Ability):null,
        Gender:p is PK2 or PK3 or PK4 or PK5 or PK6 or PK7?p.Gender switch {0=>"Male",1=>"Female",_=>null}:null,
        HeldItem:p is PK2 or PK3 or PK4 or PK5 or PK6 or PK7 && p.HeldItem>0?GameInfo.GetStrings("en").GetItemStrings(p.Context).ElementAtOrDefault(p.HeldItem):null);

    static Analysis ReadSecond(SAV2 save)
    {
        // Preserve the original check order and reject the same inputs; report
        // the first individual condition without exposing any save contents.
        if(!save.ChecksumsValid)throw Gen2ReadFailure.Create(Gen2ReadCheck.G2_CHECKSUM);
        if(save.CurrentBox>=save.BoxCount)throw Gen2ReadFailure.Create(Gen2ReadCheck.G2_CURRENT_BOX);
        if(save.PartyCount is <1 or >6)throw Gen2ReadFailure.Create(Gen2ReadCheck.G2_PARTY_COUNT);
        if(string.IsNullOrWhiteSpace(save.OT))throw Gen2ReadFailure.Create(Gen2ReadCheck.G2_TRAINER_MISSING);
        if(save.PlayedMinutes>59)throw Gen2ReadFailure.Create(Gen2ReadCheck.G2_PLAYTIME_MINUTES);
        if(save.PlayedSeconds>59)throw Gen2ReadFailure.Create(Gen2ReadCheck.G2_PLAYTIME_SECONDS);
        string Name(int id)=>SpeciesName.GetSpeciesName((ushort)id,2);
        var members=new List<Monster>();
        void Add(PKM p,int box,int slot)
        {
            if(p.Species is 0 or >251)throw Gen2ReadFailure.Create(Gen2ReadCheck.G2_OCCUPIED_SPECIES);
            if(!p.Valid)throw Gen2ReadFailure.Create(Gen2ReadCheck.G2_OCCUPIED_VALIDITY);
            members.Add(new(p.Species,Name(p.Species),p.Nickname,box,slot+1,Form:p.Species==201 && p.Form>0?((char)(97+p.Form)).ToString():null,Shiny:p.IsShiny){Observations=Observe(p),Training=Training(p),IsEgg=p.IsEgg});
        }
        for(int i=0;i<save.PartyCount;i++)Add(save.GetPartySlotAtIndex(i),0,i);
        for(int b=0;b<save.BoxCount;b++)
            for(int i=0;i<save.BoxSlotCount;i++)
            {
                var p=save.GetBoxSlotAtIndex(b,i);
                if(p.Species!=0)Add(p,b+1,i);
            }
        var dex=Enumerable.Range(1,251).Select(i=>new DexEntry(i,Name(i),save.GetSeen((ushort)i),save.GetCaught((ushort)i))).ToArray();
        return new(save.Version==GameVersion.C?"gb-c":"gb-gs",save.OT,save.TID16,
            $"{save.PlayedHours}:{save.PlayedMinutes:00}:{save.PlayedSeconds:00}",members.ToArray(),dex,save.Badges,
            0,save.IsDaycareOccupied(0),[],save.CurrentBox+1);
    }

    static PK2 Second(string format,byte[] bytes)
    {
        int size=format switch {"gb2-int-party"=>48,"gb2-int-box"=>32,_=>0};
        if(size==0 || bytes.Length!=size+23 || bytes[0]!=bytes[1] && bytes[0]!=0xFD ||
            !bytes.AsSpan(size+1,11).Contains((byte)0x50) || !bytes.AsSpan(size+12,11).Contains((byte)0x50))
            throw new InvalidDataException("Expected an international Generation II record.");
        if(bytes[0]==0xFD)throw new InvalidDataException("Eggs cannot use this transfer route.");
        byte[] single=[1,bytes[0],255,..bytes.AsSpan(1,size),..new byte[48-size],..bytes.AsSpan(1+size)];
        var p=PokeList2.ReadFromSingle(single);
        if(!p.Valid || p.Species is 0 or >251 || !PokeList2.WrapSingle(p).AsSpan().SequenceEqual(single))
            throw new InvalidDataException("Generation II record failed its round trip.");
        return p;
    }

    public TransferPayload Prepare(Dexarium.Domain.EntityFormat source,byte[] bytes,int destination,bool party)
    {
        if(source.Generation==3 && destination==3)return PrepareThird(source.Id,bytes,party);
        PKM original=source.Generation switch
        {
            1=>PokeList1.ReadFromSingle(FramePk1(source.Id,bytes)),
            2=>Second(source.Id,bytes),
            _=>throw new InvalidDataException("No verified source decoder for this generation.")
        };
        if(original.Species>151 && destination==1)
            throw new InvalidDataException("Time Capsule requires a species from the first 151.");
        if(original.Moves.Any(m=>m>251 || (source.Generation==1 || destination==1) && m>165))
            throw new InvalidDataException("An incompatible move would be lost. Time Capsule accepts only Generation I moves.");
        if(Mail(original.HeldItem))throw new InvalidDataException("Remove Mail in the game first.");
        if(original.HeldItem!=0 && !ItemStorage2.GetAllHeld().Contains((ushort)original.HeldItem))
            throw new InvalidDataException("Unsupported held item.");
        PKM result=(original,destination) switch
        {
            (PK1 one,2)=>one.ConvertToPK2(),
            (PK2 two,1)=>two.ConvertToPK1(),
            (PK1,1) or (PK2,2)=>original,
            _=>throw new InvalidDataException("No verified conversion for this generation.")
        };
        if(result is PK2 && (Mail(result.HeldItem) || result.HeldItem!=0 &&
            !ItemStorage2.GetAllHeld().Contains((ushort)result.HeldItem)))
            throw new InvalidDataException("The catch rate maps to an unsupported held item.");
        if(result is PK1 converted && original is PK2 && original.HeldItem!=0 && converted.Gen2Item!=original.HeldItem)
            throw new InvalidDataException("This held item would change during conversion.");
        // The common 25-byte block contains moves, TID, EXP, stat experience, DVs and PP.
        if(result.Species!=original.Species || result.TID16!=original.TID16 ||
            !result.Data.Slice(result is PK1?8:2,25).SequenceEqual(original.Data.Slice(original is PK1?8:2,25)) ||
            !result.Moves.SequenceEqual(original.Moves) || result.EXP!=original.EXP ||
            !result.OriginalTrainerTrash.SequenceEqual(original.OriginalTrainerTrash) ||
            !result.NicknameTrash.SequenceEqual(original.NicknameTrash) ||
            result.OriginalTrainerName!=original.OriginalTrainerName || result.Nickname!=original.Nickname)
            throw new InvalidDataException("Conversion changed identifying data or moves.");
        var warning=original==result?"Same generation.":destination==1?
            "Time Capsule · Friendship, Pokérus and met data stay in the archive. Held items become catch-rate data.":
            "Time Capsule · Friendship is initialized. Catch rate maps to "+(Observe(result).HeldItem??"no held item")+".";
        if(party && (original!=result || source.Id.Contains("box") || result.Stat_HPMax==0))
        {
            result.ResetPartyStats();
            warning+=" Party stats and status are reset.";
        }
        if(!party)warning+=" PC storage omits party-only stats.";
        byte[] single=result is PK1 first?PokeList1.WrapSingle(first):PokeList2.WrapSingle((PK2)result);
        int size=destination==1?(party?44:33):(party?48:32);
        byte[] raw=[single[1],..single.AsSpan(3,size),..single.AsSpan(single.Length-22)];
        string format=destination==1?(party?"gb-rb-int-party-v1":"gb-rb-int-box-v1"):(party?"gb2-int-party":"gb2-int-box");
        if(destination==1)FramePk1(format,raw);else Second(format,raw);
        return new(new(format,destination),raw,Observe(result),warning);
    }
}
