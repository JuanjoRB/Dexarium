using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

// Checkpoint exports the decrypted save alone. Work on a detached copy and
// take only the block checksum words from the engine's final serialization.
public sealed class KalosSave : SparseSave
{
    readonly SAV6 save;
    readonly byte[] original;
    const int Stored=232, Party=260;
    static readonly byte[] BlankBox=Blank(Stored),BlankParty=Blank(Party);
    static byte[] Blank(int length)
    {
        var data=new byte[length];
        PokeCrypto.Encrypt67(data);
        return data;
    }

    internal static SAV6 Parse(byte[] input)
    {
        if(input.Length is not (0x65600 or 0x76000))
            throw new InvalidDataException("Unexpected Generation VI main size.");
        if(!SaveUtil.TryGetSaveFile(input.ToArray(),out var parsed) || parsed is not SAV6 s)
            throw new InvalidDataException("Unable to identify the Generation VI main layout.");
        string? reason=!s.ChecksumsValid?"block checksums":
            s.PartyCount is <1 or >6?"party count":
            s.CurrentBox is <0 or >=31?"current box":
            s.PlayedMinutes>59 || s.PlayedSeconds>59?"play-time fields":
            string.IsNullOrWhiteSpace(s.OT)?"missing trainer name":null;
        if(reason!=null){
            var error=new InvalidDataException("Generation VI save validation failed.");
            error.Data["Gen6 check"]=reason;
            error.Data["Gen6 bytes"]=input.Length;
            error.Data["Gen6 checksums"]=s.ChecksumsValid;
            error.Data["Gen6 party count"]=(int)s.PartyCount;
            error.Data["Gen6 current box"]=(int)s.CurrentBox;
            error.Data["Gen6 minutes"]=(int)s.PlayedMinutes;
            error.Data["Gen6 seconds"]=(int)s.PlayedSeconds;
            error.Data["Gen6 trainer present"]=!string.IsNullOrWhiteSpace(s.OT);
            throw error;
        }
        return s;
    }

    public KalosSave(byte[] input):base(31)
    {
        original=input;
        save=Parse(input);
        string format=(save,save.Version) switch {
            (SAV6XY,GameVersion.X)=>"3ds-x",(SAV6XY,GameVersion.Y)=>"3ds-y",
            (SAV6AO,GameVersion.OR)=>"3ds-or",(SAV6AO,GameVersion.AS)=>"3ds-as",
            _=>throw new InvalidDataException("The title and Generation VI save layout disagree.")
        };
        var members=new List<Monster>();
        for(int box=0;box<=31;box++)
        for(int n=1;n<=(box==0?save.PartyCount:30);n++)
        {
            var span=At(box,n);
            if(box!=0 && Empty(span))continue;
            var raw=span.ToArray();
            PK6 p;
            try { p=PkhexEngine.ReadSixth(Format(box),raw); }
            catch(InvalidDataException e){
                e.Data["PK6 slot"]=box==0?$"Party {n}":$"Box {box}, slot {n}";
                throw;
            }
            slots.Add((box,n),raw);
            members.Add(PkhexEngine.SixthMember(p,box,n));
        }
        var dex=Enumerable.Range(1,721).Select(i=>new DexEntry(i,SpeciesName.GetSpeciesName((ushort)i,2),
            save.GetSeen((ushort)i),save.GetCaught((ushort)i))).ToArray();
        Report=new(format,save.OT,save.TID16,$"{save.PlayedHours}:{save.PlayedMinutes:00}:{save.PlayedSeconds:00}",
            members.ToArray(),dex,save.Badges,0,false,[],save.CurrentBox+1);
    }

    protected override int AvailableBoxes=>Math.Clamp((int)save.BoxesUnlocked,0,31);
    protected override string Format(int box)=>box==0?"3ds-party":"3ds-box";
    protected override Span<byte> At(int box,int slot)=>box==0?save.Data.Slice(save.GetPartyOffset(slot-1),Party):
        save.Data.Slice(save.GetBoxSlotOffset(box-1,slot-1),Stored);
    protected override bool Empty(ReadOnlySpan<byte> data)
    {
        if(base.Empty(data) || data.SequenceEqual(data.Length==Stored?BlankBox:BlankParty))return true;
        // Released or moved Pokémon can leave metadata in a checksum-valid,
        // species-zero slot. Preserve that slot verbatim unless it is filled.
        var clear=data.ToArray();
        PokeCrypto.Decrypt67(clear);
        var record=new PK6();
        clear.AsSpan().CopyTo(record.Data);
        return record.Species==0 && record.Sanity==0 && record.ChecksumValid;
    }
    protected override void Clear(int box,int slot)=>(box==0?BlankParty:BlankBox).CopyTo(At(box,slot));
    protected override void ValidateChange(int box,byte[] data)=>
        PkhexEngine.CheckSixth(save,PkhexEngine.ReadSixth(Format(box),data));

    public override byte[] Register(TradeDex[] entries)
    {
        foreach(var e in entries)
        {
            var p=Entry<PK6>(e);
            p.Version=e.OriginVersion is byte origin?(GameVersion)origin:save.Version;
            p.EncryptionConstant=e.Constant??e.Personality;
            if(save is SAV6XY xy)xy.Zukan.SetDex(p);
            else ((SAV6AO)save).Zukan.SetDex(p);
        }
        return Seal(save.PartyCount);
    }

    protected override byte[] Seal(int count)
    {
        save.Data[save.GetPartyOffset(0)+6*Party]=checked((byte)count);
        var output=save.Data.ToArray();
        int table=output.Length-0x200;
        if(output.Length!=original.Length || !output.AsSpan(table).SequenceEqual(original.AsSpan(table)))
            throw new InvalidDataException("Unexpected main metadata change.");
        var written=save.Write().Span;
        foreach(var block in save.AllBlocks)
        {
            if(output.AsSpan(block.Offset,block.Length).SequenceEqual(original.AsSpan(block.Offset,block.Length)))continue;
            int crc=table+0x1A+8*checked((int)block.ID);
            written.Slice(crc,2).CopyTo(output.AsSpan(crc));
        }
        _=Parse(output);
        return output;
    }
}
