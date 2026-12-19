using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed class AlolaSave : SparseSave
{
    readonly SAV7 save;
    readonly byte[] original;
    const int Stored=232, Party=260;
    static readonly byte[] BlankBox=Blank(Stored),BlankParty=Blank(Party);
    static byte[] Blank(int length)
    {
        var data=new byte[length];
        PokeCrypto.Encrypt67(data);
        return data;
    }

    public static bool IsAlola(string format)=>format is "3ds7-sn" or "3ds7-mn" or "3ds7-us" or "3ds7-um";
    static int Signature(int size)=>size==0x6BE00?0x6BB00:0x6C100;

    internal static SAV7 Parse(byte[] input)
    {
        // The constructor clears the signature in its input buffer.
        if(input.Length is not (0x6BE00 or 0x6CC00))
            throw new InvalidDataException("Unexpected Alola main size.");
        if(!SaveUtil.TryGetSaveFile(input.ToArray(),out var parsed) || parsed is not SAV7 s)
            throw new InvalidDataException("Unable to identify the Alola main layout.");
        if(!s.ChecksumsValid)throw new InvalidDataException("Invalid Alola block: "+s.ChecksumInfo);
        if(MemeCrypto.VerifyMemeData(input.AsSpan(Signature(input.Length),128),out var signed,MemeKeyIndex.PokedexAndSaveFile))
        {
            if(!System.Security.Cryptography.SHA256.HashData(input.AsSpan(input.Length-0x200,
                input.Length==0x6BE00?0x140:0x150)).AsSpan().SequenceEqual(signed.AsSpan(0,32)))
                throw new InvalidDataException("Alola signature does not cover this block table.");
        }
        else
        {
            // 26.12.2 can reject its own deterministic Ultra Moon output. Require
            // the entire canonical serialization, including every signature byte.
            SAV7 canonical=s is SAV7SM?new SAV7SM(input.ToArray()):new SAV7USUM(input.ToArray());
            if(!canonical.Write().Span.SequenceEqual(input))
                throw new InvalidDataException("Invalid Alola main signature.");
        }
        if(s.PartyCount is <1 or >6 || s.CurrentBox is <0 or >=32 ||
            s.PlayedMinutes>59 || s.PlayedSeconds>59 || string.IsNullOrWhiteSpace(s.OT))
            throw new InvalidDataException("Invalid trainer, party, clock or box in Alola main.");
        return s;
    }

    protected override bool Protected(int box,int slot)=>box>0 && save.GetBoxSlotFlags(box-1,slot-1)!=StorageSlotSource.None;

    public AlolaSave(byte[] input):base(32)
    {
        original=input;
        save=Parse(input);
        string format=(save,save.Version) switch {
            (SAV7SM,GameVersion.SN)=>"3ds7-sn",(SAV7SM,GameVersion.MN)=>"3ds7-mn",
            (SAV7USUM,GameVersion.US)=>"3ds7-us",(SAV7USUM,GameVersion.UM)=>"3ds7-um",
            _=>throw new InvalidDataException("The title and Generation VII save layout disagree.")
        };
        var members=new List<Monster>();
        for(int box=0;box<=32;box++)
        for(int n=1;n<=(box==0?save.PartyCount:30);n++)
        {
            var span=At(box,n);
            if(box!=0 && Empty(span))continue;
            var raw=span.ToArray();
            PK7 p;
            try { p=PkhexEngine.ReadSeventh(Format(box),raw); }
            catch(InvalidDataException e){
                e.Data["PK7 slot"]=box==0?$"Party {n}":$"Box {box}, slot {n}";
                throw;
            }
            slots.Add((box,n),raw);
            members.Add(PkhexEngine.SeventhMember(p,box,n));
        }
        var dex=(save is SAV7SM?AlolaDex.Original:AlolaDex.Ultra).Select(i=>new DexEntry(i,SpeciesName.GetSpeciesName((ushort)i,2),
            save.GetSeen((ushort)i),save.GetCaught((ushort)i))).ToArray();
        Report=new(format,save.OT,save.TID16,$"{save.PlayedHours}:{save.PlayedMinutes:00}:{save.PlayedSeconds:00}",
            members.ToArray(),dex,0,0,false,[],save.CurrentBox+1);
    }

    protected override int AvailableBoxes=>Math.Clamp((int)save.BoxesUnlocked,0,32);
    protected override string Format(int box)=>box==0?"3ds7-party":"3ds7-box";
    protected override Span<byte> At(int box,int slot)=>box==0?save.Data.Slice(save.GetPartyOffset(slot-1),Party):
        save.Data.Slice(save.GetBoxSlotOffset(box-1,slot-1),Stored);
    protected override bool Empty(ReadOnlySpan<byte> data)
    {
        if(base.Empty(data) || data.SequenceEqual(data.Length==Stored?BlankBox:BlankParty))return true;
        // Released or moved Pokémon can leave metadata in a checksum-valid,
        // species-zero slot. Preserve that slot verbatim unless it is filled.
        var clear=data.ToArray();
        PokeCrypto.Decrypt67(clear);
        var record=new PK7();
        clear.AsSpan().CopyTo(record.Data);
        return record.Species==0 && record.Sanity==0 && record.ChecksumValid;
    }
    protected override void Clear(int box,int slot)=>(box==0?BlankParty:BlankBox).CopyTo(At(box,slot));
    protected override void ValidateChange(int box,byte[] data)=>
        PkhexEngine.CheckSeventh(save,PkhexEngine.ReadSeventh(Format(box),data),storedItems:true);

    public override byte[] Register(TradeDex[] entries)
    {
        foreach(var e in entries)
        {
            if(e.Species is 0 || e.Species>save.MaxSpeciesID || e.Gender>2)
                throw new InvalidDataException("Invalid Alola registration.");
            var p=Entry<PK7>(e);
            p.Version=e.OriginVersion is byte origin?(GameVersion)origin:save.Version;
            p.EncryptionConstant=e.Constant??e.Personality;
            save.Zukan.SetDex(p);
        }
        var output=Seal(save.PartyCount);
        var check=Parse(output);
        if(entries.Any(e=>!check.GetCaught(e.Species) || !check.GetSeen(e.Species)))
            throw new InvalidDataException("Alola registration verification failed.");
        return output;
    }

    protected override byte[] Seal(int count)
    {
        save.Data[save.GetPartyOffset(0)+6*Party]=checked((byte)count);
        var output=save.Data.ToArray();
        int table=output.Length-0x200;
        int signature=Signature(output.Length);
        var written=save.Write().Span;
        // Never let serialization normalize unrelated data or team assignments.
        foreach(var block in save.AllBlocks)
        {
            if(output.AsSpan(block.Offset,block.Length).SequenceEqual(original.AsSpan(block.Offset,block.Length)))continue;
            int crc=table+0x1A+8*checked((int)block.ID);
            written.Slice(crc,2).CopyTo(output.AsSpan(crc));
        }
        written.Slice(signature,128).CopyTo(output.AsSpan(signature));
        if(!written.SequenceEqual(output))
            throw new InvalidDataException($"Alola writer changed unrelated bytes at {written.CommonPrefixLength(output):X}.");
        _=Parse(output);
        return output;
    }
}
