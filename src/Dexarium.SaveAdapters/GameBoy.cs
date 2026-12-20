using Dexarium.Domain;
using Dexarium.Engine;
using System.Buffers.Binary;

namespace Dexarium.SaveAdapters;

public sealed class GameBoy(IPokemonEngine engine,Registry registry) : RedBlue(engine,registry),ITradeWriter,ILegalitySource
{
    public byte[] Register(byte[] working,TradeDex[] entries)
    {
        var report=Read(working);
        if(AlolaSave.IsAlola(report.Format))return ((AlolaSave)SparseSave.Open(working)).Register(entries);
        if(entries.Any(e=>e.Species<1 || e.Species>report.Dex.Length || e.Gender>2))
            throw new InvalidDataException("Invalid trade registration.");
        byte[] data;
        if(Flash(report.Format))data=SparseSave.Open(working).Register(entries);
        else
        {
            data=PkhexEngine.RegisterClassic(working,entries);
            if(Second(report.Format))SealSecond(data,report.Format=="gb-c");
            else data[0x3523]=Check(data,0x2598,0x3523-0x2598);
        }
        var dex=Read(data).Dex;
        if(entries.Any(e=>!dex[e.Species-1].Seen || !dex[e.Species-1].Owned))
            throw new InvalidDataException("Pokédex verification failed.");
        return data;
    }

    static bool Flash(string format)=>format.StartsWith("gba-") || format.StartsWith("ds-") || format.StartsWith("3ds-") || AlolaSave.IsAlola(format);
    static bool Second(string format)=>format is "gb-gs" or "gb-c";
    static int Mirror(string format)=>format=="gb-c"?0x2D10:0x2D6C;

    readonly record struct ListArea(int Offset,int Capacity,int Size)
    {
        int Body=>Offset+Capacity+2;
        int Names=>Body+Capacity*Size;
        public byte[] Get(byte[] data,int i)=>[data[Offset+1+i],..data.AsSpan(Body+i*Size,Size),
            ..data.AsSpan(Names+i*11,11),..data.AsSpan(Names+(Capacity+i)*11,11)];
        public void Put(byte[] data,int i,byte[] raw)
        {
            if(i<0 || i>=Capacity || raw.Length!=Size+23)throw new InvalidDataException("Slot size or capacity mismatch.");
            data[Offset+1+i]=raw[0];
            raw.AsSpan(1,Size).CopyTo(data.AsSpan(Body+i*Size));
            raw.AsSpan(1+Size,11).CopyTo(data.AsSpan(Names+i*11));
            raw.AsSpan(12+Size,11).CopyTo(data.AsSpan(Names+(Capacity+i)*11));
        }
    }

    static ListArea Area(Analysis a,int box)
    {
        int i=box-1;
        if(Second(a.Format))return box==0?new(a.Format=="gb-c"?0x2865:0x288A,6,48):
            new(0x4000+i/7*8192+i%7*1104,20,32);
        return box==0?new(0x2F2C,6,44):new(box==a.ActiveBox?0x30C0:0x4000+i/6*8192+i%6*1122,20,33);
    }

    public IEnumerable<(Monster Member,string Format,byte[] Bytes)> ReadAll(byte[] data,Analysis report)
    {
        var flash=Flash(report.Format)?SparseSave.Open(data):null;
        foreach(var m in report.Pokemon)
        {
            var slot=flash?.Slot(m)??ReadSlot(data,report,m);
            yield return (m,slot.Format,slot.Bytes);
        }
    }

    public (string Format,byte[] Bytes) ReadSlot(byte[] data,Analysis report,Monster member)
    {
        if(Flash(report.Format))return SparseSave.Open(data).Slot(member);
        var format=report.Format switch {
            "gb-rb" or "gb-y"=>member.Box==0?"gb-rb-int-party-v1":"gb-rb-int-box-v1",
            "gb-gs" or "gb-c"=>member.Box==0?"gb2-int-party":"gb2-int-box",
            _=>throw new InvalidDataException("Unsupported save format.")
        };
        return (format,Area(report,member.Box).Get(data,member.Slot-1));
    }

    public override Analysis Read(byte[] input)
    {
        if(input.Length is not (32768 or 32784))return SparseSave.Open(input).Report;
        var a=Analyze(input);
        if(!Second(a.Format))return ReadFirst(input,a);
        CheckTitle(a,null);
        for(int box=0;box<=14;box++)
        {
            var list=Area(a,box);
            int count=input[list.Offset];
            bool blank=box>0 && count==0 && !input.AsSpan(list.Offset,1102).ContainsAnyExcept((byte)0);
            if(count>list.Capacity)throw Gen2ReadFailure.Create(Gen2ReadCheck.G2_LIST_COUNT);
            if(!blank && input[list.Offset+1+count]!=255)throw Gen2ReadFailure.Create(Gen2ReadCheck.G2_LIST_TERMINATOR);
            if(a.Pokemon.Count(p=>p.Box==box)!=count)throw Gen2ReadFailure.Create(Gen2ReadCheck.G2_LIST_OCCUPANCY);
            for(int i=0;i<count;i++)
            {
                var raw=list.Get(input,i);
                if(raw[0]!=0xFD && raw[0]!=raw[1] || raw[1] is 0 or >251 ||
                    !a.Pokemon.Any(p=>p.Box==box && p.Slot==i+1 && p.Species==raw[1]))
                    throw Gen2ReadFailure.Create(Gen2ReadCheck.G2_SLOT_IDENTITY);
            }
        }
        return a;
    }

    public override void Capture(Original source,Analysis report,CollectionData target)
    {
        if(Flash(report.Format))
        {
            var flash=SparseSave.Open(source.Bytes);
            var generation=GenerationOf(report.Format);
            foreach(var m in report.Pokemon)
            {
                var slot=flash.Slot(m);
                target.Acquire(new(slot.Format,generation,source.Info.Game),slot.Bytes,m.Observations!,new(source.Info.Id,m.Box,m.Slot));
            }
            return;
        }
        if(!Second(report.Format)){base.Capture(source,report,target);return;}
        foreach(var m in report.Pokemon)
            target.Acquire(new(m.Box==0?"gb2-int-party":"gb2-int-box",2,source.Info.Game),
                Area(report,m.Box).Get(source.Bytes,m.Slot-1),m.Observations!,new(source.Info.Id,m.Box,m.Slot));
    }

    public StorageTarget[] Storage(Original save)
    {
        var data=save.WorkingBytes??save.Bytes;
        return data.Length is 32768 or 32784?Storage(Read(data),data):SparseSave.Open(data).Storage();
    }
    static StorageTarget[] Storage(Analysis report,byte[] data)
    {
        int boxes=Second(report.Format)?14:12;
        return Enumerable.Range(0,boxes+1)
            .Where(b=>b==0 || Second(report.Format) || b==report.ActiveBox || (data[0x284C]&128)!=0)
            .Select(b=>new StorageTarget(b,report.Pokemon.Count(m=>m.Box==b),b==0?6:20)).ToArray();
    }

    public override byte[] Without(Original source,IReadOnlyDictionary<SourceSlot,string> removed)
        =>Compose(source,removed,[]);

    public byte[] Compose(Original source,IReadOnlyDictionary<SourceSlot,string> removed,IReadOnlyList<Arrival> arrivals,
        IReadOnlyDictionary<SourceSlot,byte[]>? edits=null)
    {
        edits??=new Dictionary<SourceSlot,byte[]>();
        if(removed.Count==0 && arrivals.Count==0 && edits.Count==0)return source.Bytes;
        if(source.Bytes.Length is not (32768 or 32784))return SparseSave.Open(source.Bytes).Compose(source.Info.Id,removed,arrivals,edits);
        var a=Read(source.Bytes);
        bool second=Second(a.Format);
        var original=source.Bytes;
        var allowed=Storage(a,original).Select(t=>t.Box).ToHashSet();
        if(arrivals.Any(x=>!allowed.Contains(x.Box)))throw new InvalidDataException("Storage unavailable.");
        var data=!second && removed.Count>0 ? Compact(source,removed,arrivals.Any(x=>x.Box==0)) : original.ToArray();
        var expected=new List<(int Box,string Hash)>();
        int matched=0,edited=0;
        foreach(int box in allowed.Order())
        {
            var area=Area(a,box);
            int count=original[area.Offset];
            bool dirty=false;
            var live=new List<byte[]>();
            for(int i=0;i<count;i++)
            {
                var raw=area.Get(original,i);
                var slot=new SourceSlot(source.Info.Id,box,i+1);
                if(edits.TryGetValue(slot,out var replacement))
                {
                    if(removed.ContainsKey(slot) || replacement.Length!=raw.Length)
                        throw new InvalidDataException("Invalid working edit.");
                    live.Add(replacement);
                    dirty=true;
                    edited++;
                }
                else if(!removed.TryGetValue(slot,out string? hash))live.Add(raw);
                else
                {
                    if(Digest.Hash(raw)!=hash)throw new InvalidDataException("Original slot mismatch.");
                    matched++;
                }
            }
            int retained=live.Count;
            live.AddRange(arrivals.Where(x=>x.Box==box).Select(x=>x.Bytes));
            if(box==0 && !live.Any(x=>x[0]!=0xFD))throw new InvalidOperationException("Leave a non-egg Pokémon in the party.");
            if(live.Count>area.Capacity)throw new InvalidOperationException("Destination full.");
            expected.AddRange(live.Select(x=>(box,Digest.Hash(x))));
            if(!dirty && live.Count==retained && (!second || count==retained))continue;
            if(second && box==0 && (count!=retained || live.Count!=retained) && Enumerable.Range(0,count).Any(i=>area.Get(original,i)[2] is 0x9E or >=0xB5 and <=0xBD))
                throw new InvalidOperationException("Remove party Mail in the game before changing party positions.");
            if(second && box==a.ActiveBox && !original.AsSpan(area.Offset,1102).SequenceEqual(original.AsSpan(Mirror(a.Format),1102)))
                throw new InvalidDataException("Active PC copies disagree. Save in-game before changing this box.");
            for(int i=0;i<live.Count;i++)area.Put(data,i,live[i]);
            data[area.Offset]=(byte)live.Count;
            data[area.Offset+1+live.Count]=255;
            if(second && box==a.ActiveBox)data.AsSpan(area.Offset,1102).CopyTo(data.AsSpan(Mirror(a.Format)));
            if(!second && box!=0 && box!=a.ActiveBox)
            {
                int bank=area.Offset<0x6000?0x4000:0x6000;
                int end=bank+6*1122;
                data[end]=Check(data,bank,6*1122);
                for(int i=0;i<6;i++)data[end+1+i]=Check(data,bank+i*1122,1122);
            }
        }
        if(edited!=edits.Count || matched!=removed.Count)throw new InvalidDataException("Missing source slots.");
        if(second)
        {
            // Box banks and the current-box mirror lie outside the primary checksum.
            if(edits.Keys.Any(s=>s.Box==0) || removed.Keys.Any(s=>s.Box==0) || arrivals.Any(x=>x.Box==0))SealSecond(data,a.Format=="gb-c");
        }
        else data[0x3523]=Check(data,0x2598,0x3523-0x2598);
        var check=Read(data);
        var actual=check.Pokemon.Select(m=>(m.Box,Digest.Hash(Area(check,m.Box).Get(data,m.Slot-1))));
        if(check.Format!=a.Format || check.Trainer!=a.Trainer || check.TrainerId!=a.TrainerId || !actual.SequenceEqual(expected))
            throw new InvalidDataException("Reopened save disagrees with the requested transfer.");
        return data;
    }

    static byte Check(byte[] data,int start,int length)=>unchecked((byte)~data[start..(start+length)].Sum(b=>(int)b));

    static void SealSecond(byte[] data,bool crystal)
    {
        int end=crystal?0x2B83:0x2D69;
        ushort sum=unchecked((ushort)data[0x2009..end].Sum(b=>(int)b));
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(crystal?0x2D0D:0x2D69),sum);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(crystal?0x1F0D:0x7E6D),sum);
        if(crystal)data.AsSpan(0x2009,0xB7A).CopyTo(data.AsSpan(0x1209));
        else
        {
            foreach(var (first,last,backup) in new[]{(0x2009,0x222F,0x15C7),(0x222F,0x23D9,0x3D69),
                (0x23D9,0x2856,0x0C6B),(0x2856,0x288A,0x7E39),(0x288A,0x2D69,0x10E8)})
                data.AsSpan(first,last-first).CopyTo(data.AsSpan(backup));
        }
    }
}
