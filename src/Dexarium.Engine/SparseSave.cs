using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

// Both flash layouts have packed parties and sparse PC boxes. Each adapter seals only its active blocks.
public abstract class SparseSave(int boxes)
{
    protected readonly Dictionary<(int Box,int Slot),byte[]> slots=new();
    public Analysis Report {get;protected init;}=null!;
    public static SparseSave Open(byte[] data)=>data.Length is 0x6BE00 or 0x6CC00?new AlolaSave(data):data.Length is 0x65600 or 0x76000?new KalosSave(data):data.Length is 524288 or 524410?DsSave.Parse(data):new AdvanceSave(data);
    protected abstract string Format(int box);
    protected abstract Span<byte> At(int box,int slot);
    protected virtual void ValidateChange(int box,byte[] data) { }
    public abstract byte[] Register(TradeDex[] entries);
    protected static void Patch(ReadOnlySpan<byte> before,ReadOnlySpan<byte> after,Span<byte> target)
    {
        for(int i=0;i<before.Length;i++)if(before[i]!=after[i])target[i]=after[i];
    }

    protected static T Entry<T>(TradeDex e) where T:PKM,new()=>new T {
        Species=e.Species,PID=e.Personality,Form=e.Form,Gender=e.Gender,Language=e.Language,
        SID16=(ushort)(e.Personality^(e.Personality>>16)^(e.Shiny?0u:16u))
    };

    protected abstract byte[] Seal(int count);
    protected virtual bool Empty(ReadOnlySpan<byte> data)=>!data.ContainsAnyExcept((byte)0);
    protected virtual void Clear(int box,int slot)=>At(box,slot).Clear();
    PKM Read(int box,byte[] bytes)=>PkhexEngine.Seventh(Format(box))?PkhexEngine.ReadSeventh(Format(box),bytes):
        PkhexEngine.Sixth(Format(box))?PkhexEngine.ReadSixth(Format(box),bytes):
        PkhexEngine.Fifth(Format(box))?PkhexEngine.ReadFifth(Format(box),bytes):
        PkhexEngine.Fourth(Format(box))?
        PkhexEngine.ReadFourth(Format(box),bytes):PkhexEngine.ReadThird(Format(box),bytes);

    public (string Format,byte[] Bytes) Slot(Monster m)=>(Format(m.Box),slots[(m.Box,m.Slot)].ToArray());
    protected virtual bool Protected(int box,int slot)=>false;
    protected virtual int AvailableBoxes=>boxes;
    public StorageTarget[] Storage()=>Enumerable.Range(0,AvailableBoxes+1).Select(b=>{
        int capacity=b==0?6:30;
        return new StorageTarget(b,slots.Keys.Count(k=>k.Box==b)+Enumerable.Range(1,capacity).Count(n=>Protected(b,n) && !slots.ContainsKey((b,n))),capacity,
            Enumerable.Range(1,capacity).FirstOrDefault(n=>!slots.ContainsKey((b,n)) && !Protected(b,n)));
    }).ToArray();

    public byte[] Compose(Guid save,IReadOnlyDictionary<SourceSlot,string> removed,IReadOnlyList<Arrival> arrivals,
        IReadOnlyDictionary<SourceSlot,byte[]> edits)
    {
        var expected=new Dictionary<(int Box,int Slot),byte[]>();
        int count=0,matched=0;
        foreach(var (key,data) in slots.OrderBy(x=>x.Key))
        {
            var source=new SourceSlot(save,key.Box,key.Slot);
            if(Protected(key.Box,key.Slot) && (removed.ContainsKey(source) || edits.ContainsKey(source)))
                throw new InvalidOperationException("Remove this Pokémon from its battle team in game first.");
            if(removed.TryGetValue(source,out var hash))
            {
                var pokemon=Read(key.Box,data);
                if(pokemon.IsEgg)throw new InvalidOperationException("Hatch this Egg before moving it.");
                if(Digest.Hash(data)!=hash || PkhexEngine.Linked(pokemon))
                    throw new InvalidDataException("Slot changed or linked data is present. Separate fused Pokémon and remove Mail or seals in game first.");
                Clear(key.Box,key.Slot);
                matched++;
                continue;
            }
            var raw=data;
            if(edits.TryGetValue(source,out var edit))
            {
                if(edit.Length!=data.Length)throw new InvalidDataException("Invalid edit size.");
                ValidateChange(key.Box,edit);
                raw=edit;
                matched++;
            }
            if(key.Box==0)At(0,key.Slot).Clear();
            expected.Add(key.Box==0?(0,++count):key,raw);
        }
        if(matched!=removed.Count+edits.Count)throw new InvalidDataException("Missing source slot.");
        foreach(var a in arrivals)
        {
            int n=a.Box==0?++count:a.Slot??0;
            if(a.Box<0 || a.Box>AvailableBoxes || n<1 || n>(a.Box==0?6:30) || a.Bytes.Length!=At(a.Box,n).Length
                || Protected(a.Box,n) || !expected.TryAdd((a.Box,n),a.Bytes) || !Empty(At(a.Box,n)))
                throw new InvalidOperationException("Destination is occupied or unavailable.");
            ValidateChange(a.Box,a.Bytes);
        }
        foreach(var (k,data) in expected)data.CopyTo(At(k.Box,k.Slot));
        if(!expected.Any(x=>x.Key.Box==0 && !Read(0,x.Value).IsEgg))
            throw new InvalidOperationException("Leave a non-egg Pokémon in the party.");
        var output=Seal(count);
        var check=Open(output);
        if(check.Report.Format!=Report.Format || check.Report.Trainer!=Report.Trainer || check.Report.TrainerId!=Report.TrainerId ||
           check.slots.Count!=expected.Count || expected.Any(x=>!check.slots.TryGetValue(x.Key,out var data) || !data.SequenceEqual(x.Value)))
            throw new InvalidDataException("Flash working save verification failed.");
        return output;
    }
}
