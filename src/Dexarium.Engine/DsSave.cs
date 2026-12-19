using Dexarium.Domain;
using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dexarium.Engine;

public sealed class DsSave : SparseSave
{
    const int Partition=0x40000, Raw=2*Partition;
    readonly byte[] original,output;
    readonly SAV4 save;
    readonly int general,storage,storageSize,footerSize;
    static readonly byte[] BlankBox=Blank(136),BlankParty=Blank(236);
    static byte[] Blank(int length)
    {
        var bytes=new byte[length];
        PokeCrypto.Encrypt45(bytes);
        return bytes;
    }

    public static SparseSave Parse(byte[] input)
    {
        if(input.Length!=Raw && (input.Length!=Raw+122 || !input.AsSpan().EndsWith("|-DESMUME SAVE-|"u8)))
            throw new InvalidDataException("Expected 512 KiB raw DS data or a DeSmuME footer.");
        if(!SaveUtil.TryGetSaveFile(input.ToArray(),out var parsed))
        {
            var error=new InvalidDataException("Unsupported Nintendo DS save structure.");
            var raw=input.AsSpan(0,Raw);
            error.Data["DS bytes"]=input.Length;
            error.Data["DS all zero"]=raw.IndexOfAnyExcept((byte)0)<0;
            error.Data["DS all FF"]=raw.IndexOfAnyExcept((byte)255)<0;
            error.Data["DS halves identical"]=raw[..Partition].SequenceEqual(raw[Partition..]);
            // Fixed layout metadata only. Never log trainer text or Pokémon bytes.
            foreach(int end in new[]{0xcf2c,0x1f110,Partition+0xcf2c,Partition+0x1f110})
            {
                error.Data[$"DS footer {end} size"]=ReadUInt32LittleEndian(raw[(end-12)..]);
                error.Data[$"DS footer {end} magic"]=ReadUInt32LittleEndian(raw[(end-8)..]);
            }
            throw error;
        }
        return parsed switch {
            SAV4 four=>new DsSave(input,four),
            SAV5 five=>new UnovaSave(input,five),
            _=>throw new InvalidDataException("Unsupported DS layout.")
        };
    }

    DsSave(byte[] input,SAV4 s):base(18)
    {
        original=input;
        output=input.ToArray();
        save=s;
        var (format,start,end)=s switch {
            SAV4DP=>("ds-dp",0xc100,0x1e2e0),
            SAV4Pt=>("ds-pt",0xcf2c,0x1f110),
            SAV4HGSS=>("ds-hgss",0xf700,0x21a10),
            _=>throw new InvalidDataException("Unsupported Generation IV layout.")
        };
        storageSize=end-start;
        footerSize=s is SAV4HGSS?16:20;
        general=Active(0,s.General.Length);
        storage=Active(start,storageSize);
        bool generalMatches=s.General.SequenceEqual(input.AsSpan(general,s.General.Length));
        string? check=!generalMatches?"active general block selection":s.CurrentBox is <0 or >=18?"current box":
            s.PartyCount is <1 or >6?"party count":string.IsNullOrWhiteSpace(s.OT)?"missing trainer name":
            s.PlayedMinutes>59 || s.PlayedSeconds>59?"play-time fields":null;
        if(check!=null){
            var error=new InvalidDataException("Generation IV save validation failed.");
            error.Data["DS check"]=check;
            error.Data["DS general matches"]=generalMatches;
            error.Data["DS party count"]=(int)s.PartyCount;
            error.Data["DS current box"]=(int)s.CurrentBox;
            error.Data["DS minutes"]=(int)s.PlayedMinutes;
            error.Data["DS seconds"]=(int)s.PlayedSeconds;
            error.Data["DS trainer present"]=!string.IsNullOrWhiteSpace(s.OT);
            throw error;
        }
        var members=new List<Monster>();
        for(int b=0;b<=18;b++)
        for(int n=1;n<=(b==0?s.PartyCount:30);n++)
        {
            var raw=At(b,n);
            if(b!=0 && Empty(raw))continue;
            var data=raw.ToArray();
            var p=PkhexEngine.ReadFourth(Format(b),data);
            slots.Add((b,n),data);
            members.Add(PkhexEngine.FourthMember(p,b,n));
        }
        var dex=Enumerable.Range(1,493).Select(i=>new DexEntry(i,SpeciesName.GetSpeciesName((ushort)i,2),
            s.GetSeen((ushort)i),s.GetCaught((ushort)i))).ToArray();
        Report=new(format,s.OT,s.TID16,$"{s.PlayedHours}:{s.PlayedMinutes:00}:{s.PlayedSeconds:00}",
            members.ToArray(),dex,s is SAV4HGSS hg?hg.Badges16:s.Badges,0,false,[],s.CurrentBox+1);
    }

    int Active(int start,int length)
    {
        int footer=start+length-20;
        int pos=start+Partition*SAV4BlockDetection.CompareFooters(original,footer,footer+Partition);
        var block=original.AsSpan(pos,length);
        int storedLength=ReadInt32LittleEndian(block[^12..]);
        uint magic=ReadUInt32LittleEndian(block[^8..]);
        int storedChecksum=ReadUInt16LittleEndian(block[^2..]);
        int calculatedChecksum=Checksums.CRC16_CCITT(block[..^footerSize]);
        if(storedLength!=length || magic!=save.Magic || storedChecksum!=calculatedChecksum){
            var error=new InvalidDataException("Active DS block header or checksum failed.");
            error.Data["DS block"]=start==0?"general":"storage";
            error.Data["DS block offset"]=pos;
            error.Data["DS block length"]=storedLength;
            error.Data["DS expected length"]=length;
            error.Data["DS magic valid"]=magic==save.Magic;
            error.Data["DS checksum valid"]=storedChecksum==calculatedChecksum;
            throw error;
        }
        return pos;
    }

    protected override string Format(int box)=>box==0?"ds-party":"ds-box";
    protected override Span<byte> At(int box,int slot)=>box==0?
        output.AsSpan(general+save.GetPartyOffset(slot-1),236):
        output.AsSpan(storage+save.GetBoxSlotOffset(box-1,slot-1),136);
    protected override bool Empty(ReadOnlySpan<byte> data)=>base.Empty(data) ||
        data.SequenceEqual(data.Length==136?BlankBox:BlankParty);
    protected override void Clear(int box,int slot)=>(box==0?BlankParty:BlankBox).CopyTo(At(box,slot));

    protected override void ValidateChange(int box,byte[] data)
    {
        var p=PkhexEngine.ReadFourth(Format(box),data);
        PkhexEngine.CheckFourthForm(save,p);
        if(p.IsEgg || PkhexEngine.Linked(p) || p.HeldItem!=0 && !save.HeldItems.Contains((ushort)p.HeldItem))
            throw new InvalidDataException("This Pokémon or held item cannot be written safely to this game.");
    }

    public override byte[] Register(TradeDex[] entries)
    {
        var before=save.General.ToArray();
        foreach(var e in entries)save.Dex.SetDex(Entry<PK4>(e));
        Patch(before,save.General,output.AsSpan(general));
        return Seal(save.PartyCount);
    }

    protected override byte[] Seal(int count)
    {
        output[general+save.GetPartyOffset(0)-4]=(byte)count;
        if(save is SAV4HGSS)
        {
            // HGSS tracks PC boxes changed since the previous save.
            var flags=output.AsSpan(storage+0x12004,4);
            int mask=ReadInt32LittleEndian(flags);
            for(int b=0;b<18;b++)
            {
                int pos=storage+save.GetBoxOffset(b);
                if(!original.AsSpan(pos,4080).SequenceEqual(output.AsSpan(pos,4080)))mask|=1<<b;
            }
            WriteInt32LittleEndian(flags,mask);
        }
        foreach(var (offset,length) in new[]{(general,save.General.Length),(storage,storageSize)})
        {
            var block=output.AsSpan(offset,length);
            if(!block.SequenceEqual(original.AsSpan(offset,length)))
                WriteUInt16LittleEndian(block[^2..],Checksums.CRC16_CCITT(block[..^footerSize]));
        }
        return output;
    }
}
