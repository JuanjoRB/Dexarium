using Dexarium.Domain;
using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine : IAdvanceCodec
{
    internal static bool Third(string f)=>f is "gba-party" or "gba-box" or "pk3" or "ek3";
    internal static PK3 ReadThird(string f,byte[] bytes)
    {
        if(!Third(f) || bytes.Length is not (80 or 100) || f=="gba-party" && bytes.Length!=100 || f=="gba-box" && bytes.Length!=80)
            throw new InvalidDataException("Invalid Generation III record size.");
        var clear=bytes.ToArray();
        if(f!="pk3")PokeCrypto.Decrypt3(clear);
        var p=new PK3(clear);
        if(!p.FlagHasSpecies || !p.Valid || !p.ChecksumValid || p.FlagIsBadEgg || p.Species is 0 or >386 ||
           !WriteThird(f,p,bytes.Length).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Invalid Generation III Pokémon or checksum.");
        return p;
    }

    static byte[] WriteThird(string f,PK3 p,int size)
    {
        var data=new byte[size];
        p.RefreshChecksum();
        if(f=="pk3")
        {
            if(size==100)p.WriteDecryptedDataParty(data);else p.WriteDecryptedDataStored(data);
        }
        else if(size==100)p.WriteEncryptedDataParty(data);else p.WriteEncryptedDataStored(data);
        return data;
    }

    public Attributes InspectThird(string format,byte[] data)=>Observe(ReadThird(format,data));
    public byte[] ExportThird(string format,byte[] data)=>WriteThird("pk3",ReadThird(format,data),data.Length);

    internal static bool ThirdMail(PK3 p)=>SAV3.IsMail(p.HeldItem);
    static TransferPayload PrepareThird(string format,byte[] data,bool party)
    {
        var p=ReadThird(format,data);
        if(p.IsEgg || ThirdMail(p) || p.Moves.Any(m=>m>354) ||
            p.HeldItem!=0 && !new SAV3E(false).HeldItems.Contains((ushort)p.HeldItem))
            throw new InvalidDataException("Eggs, Mail and incompatible items or moves cannot transfer.");
        if(party && p.Species==386)throw new InvalidDataException("Deoxys stats vary by game. Choose a PC box.");
        if(party)
        {
            if(data.Length==80)p.ResetPartyStats();
            p.HeldMailID=-1;
        }
        var target=party?"gba-party":"gba-box";
        var bytes=WriteThird(target,p,party?100:80);
        var result=ReadThird(target,bytes);
        if(!result.Data[..80].SequenceEqual(p.Data[..80]))throw new InvalidDataException("Pokémon data changed.");
        return new(new(target,3),bytes,Observe(result),party?
            "GBA party · PC stats are recalculated and the mail link cleared.":"GBA PC · Party stats stay in the archive.");
    }

    internal static Monster ThirdMember(PK3 p,int box,int slot)=>new(p.Species,SpeciesName.GetSpeciesName(p.Species,2),
        p.Nickname,box,slot,Observe(p).Form,p.IsShiny){Observations=Observe(p),Training=Training(p),IsEgg=p.IsEgg};
}

// Keep the container as the authority. PKHeX reads a detached copy and never serializes the flash image.
public sealed class AdvanceSave : SparseSave
{
    const int Sector=4096, Block=3968, Group=14*Sector;
    readonly byte[] input;
    readonly int[] offsets=new int[14];
    readonly byte[] body=new byte[14*Block];
    readonly int party;

    public AdvanceSave(byte[] bytes) : base(14)
    {
        input=bytes;
        int size=bytes.Length>=131072?131072:65536;
        if(bytes.Length<size || bytes.Length-size>8192)throw new InvalidDataException("Unsupported GBA save size.");
        // Locate sector zero even when the physical order rotates. A wrapper must have a unique boundary.
        var candidates=new List<(int Start,int Group,int Zero)>();
        for(int start=0;start<=bytes.Length-size;start++)
        for(int g=0;g<(size==65536?1:2);g++)
        {
            int pos=start+g*Group;
            if(ReadUInt32LittleEndian(bytes.AsSpan(pos+4088))!=0x08012025)continue;
            uint count=ReadUInt32LittleEndian(bytes.AsSpan(pos+4092));
            int mask=0,zero=0;
            for(int i=0;i<14;i++)
            {
                var footer=bytes.AsSpan(pos+i*Sector+4084,12);
                int id=ReadUInt16LittleEndian(footer);
                if(id>=14 || ReadUInt32LittleEndian(footer[4..])!=0x08012025 || ReadUInt32LittleEndian(footer[8..])!=count)break;
                if(id==0)zero=pos+i*Sector;
                mask|=1<<id;
            }
            if(mask==16383)candidates.Add((start,g,zero));
        }
        if(candidates.Select(c=>c.Start).Distinct().Count()!=1)throw new InvalidDataException("Missing or ambiguous GBA save sectors.");
        var active=candidates.Count==1?candidates[0]:
            candidates[SAV3BlockDetection.CompareFooters(bytes,candidates[0].Zero,candidates[1].Zero)];
        int origin=active.Start+active.Group*Group;
        var scratch=new byte[131072];
        bytes.AsSpan(origin,Group).CopyTo(scratch);
        for(int i=0;i<14;i++)
        {
            int pos=origin+i*Sector;
            var span=bytes.AsSpan(pos,Sector);
            int id=ReadUInt16LittleEndian(span[4084..]);
            if(Checksums.CheckSum32(span[..Block])!=ReadUInt16LittleEndian(span[4086..]))
                throw new InvalidDataException("Active GBA sector checksum failed.");
            offsets[id]=pos;
            span[..Block].CopyTo(body.AsSpan(id*Block));
        }
        if(!SaveUtil.TryGetSaveFile(scratch,out var parsed) || parsed is not SAV3 s || s.Japanese ||
           s.CurrentBox is <0 or >=14 || s.PartyCount is <1 or >6 || s.PlayedMinutes>59 || s.PlayedSeconds>59 || string.IsNullOrWhiteSpace(s.OT))
            throw new InvalidDataException("Expected an international GBA save with a party.");
        save=s;
        string format=s switch {SAV3RS=>"gba-rs",SAV3E=>"gba-e",SAV3FRLG=>"gba-frlg",_=>throw new InvalidDataException()};
        party=Block+(s is SAV3FRLG?56:568);
        if(body[party-4]!=s.PartyCount)throw new InvalidDataException("Party counter mismatch.");
        var members=new List<Monster>();
        for(int b=0;b<=14;b++)
        for(int n=1;n<=(b==0?s.PartyCount:30);n++)
        {
            var raw=At(b,n);
            if(b!=0 && !raw.ContainsAnyExcept((byte)0))continue;
            var data=raw.ToArray();
            var p=PkhexEngine.ReadThird(Format(b),data);
            slots.Add((b,n),data);
            members.Add(PkhexEngine.ThirdMember(p,b,n));
        }
        var dex=Enumerable.Range(1,386).Select(i=>new DexEntry(i,SpeciesName.GetSpeciesName((ushort)i,2),
            s.GetSeen((ushort)i),s.GetCaught((ushort)i))).ToArray();
        Report=new(format,s.OT,s.TID16,$"{s.PlayedHours}:{s.PlayedMinutes:00}:{s.PlayedSeconds:00}",
            members.ToArray(),dex,s.Badges,0,false,[],s.CurrentBox+1);
    }

    protected override string Format(int box)=>box==0?"gba-party":"gba-box";
    protected override Span<byte> At(int box,int slot)=>box==0?body.AsSpan(party+(slot-1)*100,100):
        body.AsSpan(5*Block+4+((box-1)*30+slot-1)*80,80);
    readonly SAV3 save;
    public bool HasDex=>save.GetEventFlag(save switch {SAV3FRLG=>0x829,SAV3E=>0x861,_=>0x801});
    public bool National=>save.NationalDex;
    public bool Network=>save is SAV3FRLG f && f.GetEventFlag(0x844);

    public override byte[] Register(TradeDex[] entries)
    {
        var small=save.Small.ToArray();
        var large=save.Large.ToArray();
        foreach(var e in entries)
        {
            save.SetSeen(e.Species,true);
            save.SetCaught(e.Species,true);
        }
        Patch(small,save.Small,body);
        Patch(large,save.Large,body.AsSpan(Block));
        return Seal(save.PartyCount);
    }

    protected override byte[] Seal(int count)
    {
        body[party-4]=(byte)count;
        var output=input.ToArray();
        for(int id=0;id<14;id++)
        {
            var block=body.AsSpan(id*Block,Block);
            var sector=output.AsSpan(offsets[id],Sector);
            if(block.SequenceEqual(sector[..Block]))continue;
            block.CopyTo(sector);
            WriteUInt16LittleEndian(sector[4086..],Checksums.CheckSum32(block));
        }
        return output;
    }
}
