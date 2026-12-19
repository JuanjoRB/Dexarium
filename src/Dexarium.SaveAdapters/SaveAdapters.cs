using Dexarium.Domain;

namespace Dexarium.SaveAdapters;

public class RedBlue(IPokemonEngine engine, Registry registry) : ISaveAdapter, IEntityCapture, IWorkingSave
{
    protected int GenerationOf(string format)=>registry.Games.First(g=>g.Format==format).Generation;
    protected Analysis Analyze(byte[] data)=>engine.Analyze(data);
    public virtual Analysis Read(byte[] input)=>ReadFirst(input,null);

    protected Analysis ReadFirst(byte[] input,Analysis? decoded)
    {
        if (input.Length != 32768) throw new InvalidDataException("Expected exactly 32 KiB of raw Game Boy SRAM.");
        int CheckList(int offset, int capacity, int stride)
        {
            int count = input[offset];
            if (count > capacity || input[offset + 1 + count] != 255)
                throw new InvalidDataException($"Invalid list at {offset:X}.");
            for (int i = 0; i < count; i++)
            {
                byte species = input[offset + 1 + i];
                if (species is 0 or 255 || species != input[offset + capacity + 2 + i * stride])
                    throw new InvalidDataException("Species list disagrees with record.");
            }
            return count;
        }
        int party = CheckList(0x2F2C, 6, 44);
        int boxes = CheckList(0x30C0, 20, 33);
        int index = input[0x284C];
        if ((index & 128) != 0)
            for (int b = 0; b < 12; b++)
                if (b != (index & 127))
                    boxes += CheckList(0x4000 + b / 6 * 0x2000 + b % 6 * 1122, 20, 33);
        var result = decoded??Analyze(input);
        if (result.Pokemon.Length != party + boxes)
            throw new InvalidDataException("Not all occupied slots could be decoded.");
        if(result.Format!="gb-rb" && !(decoded!=null && result.Format=="gb-y"))
            throw new InvalidDataException("Unsupported Red/Blue layout.");
        CheckTitle(result, null);
        return result;
    }

    public virtual void Capture(Original source, Analysis report, CollectionData target)
    {
        if (report.Format is not ("gb-rb" or "gb-y") || !registry.Games.Any(g=>g.Format==report.Format && g.EntityReadable && g.Entity=="PK1"))
            throw new InvalidDataException("Entity capture unavailable.");
        // Party and box records have separate species lists and two fixed-width name arrays.
        // Copy the live box from WRAM's save area rather than its potentially stale mirror.
        foreach (var m in report.Pokemon)
        {
            int box=m.Box-1, slot=m.Slot-1;
            bool party=box<0;
            int offset=party ? 0x2F2C : m.Box==report.ActiveBox ? 0x30C0 :
                0x4000 + box/6*0x2000 + box%6*1122;
            int capacity=party ? 6 : 20, stride=party ? 44 : 33;
            int records=offset+capacity+2;
            int names=records+capacity*stride+slot*11;
            var bytes=new byte[1+stride+22];
            bytes[0]=source.Bytes[offset+1+slot];
            source.Bytes.AsSpan(records+slot*stride,stride).CopyTo(bytes.AsSpan(1));
            source.Bytes.AsSpan(names,11).CopyTo(bytes.AsSpan(1+stride));
            source.Bytes.AsSpan(names+capacity*11,11).CopyTo(bytes.AsSpan(12+stride));
            target.Acquire(new(party ? "gb-rb-int-party-v1" : "gb-rb-int-box-v1",1,source.Info.Game),
                bytes,m.Observations ?? throw new InvalidDataException("Missing observations."),
                new(source.Info.Id,m.Box,m.Slot));
        }
    }

    // Replay immutable source coordinates so compaction never changes identity.
    public virtual byte[] Without(Original source,IReadOnlyDictionary<SourceSlot,string> removed)
        => Compact(source,removed,false);

    protected byte[] Compact(Original source,IReadOnlyDictionary<SourceSlot,string> removed,bool incomingParty)
    {
        var report=Read(source.Bytes);
        var captures=new CollectionData();
        Capture(source,report,captures);
        var live=captures.Representations.ToDictionary(r=>r.Source!,r=>r.Sha256);
        foreach(var (slot,hash) in removed)
            if(!live.TryGetValue(slot,out var actual) || actual!=hash)
                throw new InvalidDataException("Save slot no longer matches its captured bytes.");
        var remaining=live.Where(x=>!removed.ContainsKey(x.Key)).OrderBy(x=>x.Key.Box).ThenBy(x=>x.Key.Slot).ToArray();
        if(!incomingParty && !remaining.Any(x=>x.Key.Box==0))
            throw new InvalidOperationException("Leave at least one Pokémon in the party.");
        var data=source.Bytes.ToArray();
        byte Check(int start,int size)
        {
            int sum=0;
            foreach(byte b in data.AsSpan(start,size)) sum+=b;
            return unchecked((byte)~sum);
        }
        foreach(var group in removed.Keys.GroupBy(x=>x.Box))
        {
            int box=group.Key-1;
            bool party=box<0, inactive=!party && group.Key!=report.ActiveBox;
            int bank=0x4000+box/6*8192;
            int offset=party?0x2F2C:inactive?bank+box%6*1122:0x30C0;
            int capacity=party?6:20, stride=party?44:33;
            int records=offset+capacity+2, names=records+capacity*stride;
            foreach(var slot in group.OrderByDescending(x=>x.Slot))
            {
                int count=--data[offset];
                void Shift(int start,int width)
                {
                    data.AsSpan(start+slot.Slot*width,(count+1-slot.Slot)*width)
                        .CopyTo(data.AsSpan(start+(slot.Slot-1)*width));
                }
                Shift(offset+1,1);
                data[offset+1+count]=255;
                Shift(records,stride);
                Shift(names,11);
                Shift(names+capacity*11,11);
            }
            if(inactive)
            {
                int end=bank+6*1122;
                data[end]=Check(bank,6*1122);
                for(int i=0;i<6;i++)data[end+1+i]=Check(bank+i*1122,1122);
            }
        }
        data[0x3523]=Check(0x2598,0x3523-0x2598);
        var verified=new CollectionData();
        Capture(source with { Bytes=data },Read(data),verified);
        if(!verified.Representations.Select(r=>(r.Source!.Box,r.Sha256))
            .SequenceEqual(remaining.Select(x=>(x.Key.Box,x.Value))))
            throw new InvalidDataException("Unexpected change to a remaining Pokémon.");
        return data;
    }

    public void CheckTitle(Analysis result, string? title)
    {
        if (!registry.Games.Any(g => g.Format == result.Format && g.Recognized && g.Readable
            && g.EntityReadable && (title == null || g.Game == title)))
            throw new InvalidDataException("Game or format unavailable.");
    }
}
