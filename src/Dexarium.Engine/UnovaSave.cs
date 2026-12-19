using Dexarium.Domain;
using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dexarium.Engine;

internal sealed class UnovaSave : SparseSave
{
    readonly SAV5 save;
    readonly byte[] original,output;
    readonly int available;
    protected override int AvailableBoxes=>available;
    static readonly byte[] BlankBox=Blank(136),BlankParty=Blank(220);
    static byte[] Blank(int size)
    {
        var data=new byte[size];
        PokeCrypto.Encrypt45(data);
        return data;
    }

    internal UnovaSave(byte[] bytes,SAV5 s):base(24)
    {
        save=s;
        original=bytes;
        output=bytes.ToArray();
        string format=(s,s.Version) switch {
            (SAV5BW,GameVersion.B)=>"ds-black",(SAV5BW,GameVersion.W)=>"ds-white",
            (SAV5B2W2,GameVersion.B2)=>"ds-black2",(SAV5B2W2,GameVersion.W2)=>"ds-white2",
            _=>throw new InvalidDataException("The Unova version and block layout disagree.")
        };
        if(!s.ChecksumsValid || s.PartyCount is <1 or >6 || s.CurrentBox is <0 or >=24 ||
           string.IsNullOrWhiteSpace(s.OT) || s.PlayedMinutes>59 || s.PlayedSeconds>59)
            throw new InvalidDataException("Invalid Unova checksum, trainer, party or PC.");
        available=s.BoxesUnlocked;
        if(available is <0 or >24)throw new InvalidDataException("Invalid unlocked box count.");
        var members=new List<Monster>();
        for(int box=0;box<=24;box++)
        for(int slot=1;slot<=(box==0?s.PartyCount:30);slot++)
        {
            var data=At(box,slot);
            if(box!=0 && Empty(data))continue;
            var raw=data.ToArray();
            PK5 p;
            try{p=PkhexEngine.ReadFifth(Format(box),raw);}
            catch(InvalidDataException e){
                e.Data["PK5 slot"]=box==0?$"Party {slot}":$"Box {box}, slot {slot}";
                throw;
            }
            slots.Add((box,slot),raw);
            members.Add(PkhexEngine.FifthMember(p,box,slot));
        }
        var dex=Enumerable.Range(1,649).Select(i=>new DexEntry(i,SpeciesName.GetSpeciesName((ushort)i,2),
            s.GetSeen((ushort)i),s.GetCaught((ushort)i))).ToArray();
        Report=new(format,s.OT,s.TID16,$"{s.PlayedHours}:{s.PlayedMinutes:00}:{s.PlayedSeconds:00}",
            members.ToArray(),dex,s.Misc.Badges,0,false,[],s.CurrentBox+1);
    }

    protected override string Format(int box)=>box==0?"ds5-party":"ds5-box";
    protected override Span<byte> At(int box,int slot)=>box==0?output.AsSpan(save.GetPartyOffset(slot-1),220):
        output.AsSpan(save.GetBoxSlotOffset(box-1,slot-1),136);
    protected override bool Empty(ReadOnlySpan<byte> data)
    {
        if(base.Empty(data) || data.SequenceEqual(data.Length==136?BlankBox:BlankParty))return true;
        var clear=data.ToArray();
        PokeCrypto.Decrypt45(clear);
        var record=new PK5();
        clear.AsSpan().CopyTo(record.Data);
        return record.Species==0 && record.Sanity==0 && record.ChecksumValid && record.Valid;
    }
    protected override void Clear(int box,int slot)=>(box==0?BlankParty:BlankBox).CopyTo(At(box,slot));
    protected override void ValidateChange(int box,byte[] data)=>
        PkhexEngine.CheckFifth(save,PkhexEngine.ReadFifth(Format(box),data));

    int dexOffset=-1;
    public override byte[] Register(TradeDex[] entries)
    {
        dexOffset=save is SAV5BW?0x21600:0x21400;
        var block=save.AllBlocks.ToArray().Single(b=>b.Offset==dexOffset);
        foreach(var e in entries)save.Zukan.SetDex(Entry<PK5>(e));
        save.Data.Slice(block.Offset,block.Length).CopyTo(output.AsSpan(block.Offset));
        return Seal(save.PartyCount);
    }

    protected override byte[] Seal(int count)
    {
        output[save.GetPartyOffset(0)-4]=(byte)count;
        // Only party/PC and explicitly registered Pokédex payloads change. Each has a local CRC and a copy in the final table.
        // The table itself has a separate CRC after its footer. Never serialize backup or DLC data.
        var blocks=save.AllBlocks.ToArray();
        var table=blocks[^1];
        for(int i=0;i<blocks.Length-1;i++)
        {
            var block=blocks[i];
            var payload=output.AsSpan(block.Offset,block.Length);
            if(payload.SequenceEqual(original.AsSpan(block.Offset,block.Length)))continue;
            if((i is <1 or >24) && block.Offset!=save.GetPartyOffset(0)-8 && block.Offset!=dexOffset)
                throw new InvalidDataException("Unexpected change outside the party and PC.");
            var crc=Checksums.CRC16_CCITT(payload);
            WriteUInt16LittleEndian(output.AsSpan(block.Offset+block.Length+2),crc);
            WriteUInt16LittleEndian(output.AsSpan(table.Offset+2*i),crc);
        }
        WriteUInt16LittleEndian(output.AsSpan(table.Offset+table.Length+14),
            Checksums.CRC16_CCITT(output.AsSpan(table.Offset,table.Length)));
        return output;
    }
}
