using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.SaveAdapters;
using PKHeX.Core;

public class TradingTests : IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string PathOf(string f)=>Path.Combine(dir,f);
    readonly PkhexEngine engine=new();
    readonly Library lib;
    public TradingTests()
    {
        lib=new(Fixture.Store,new GameBoy(engine,Registry.Default),engine);
        lib.Open(PathOf("test.dexarium"),true);
    }
    public void Dispose()=>Directory.Delete(dir,true);

    [Theory]
    [InlineData(1,64,0,25,0,65,false)]
    [InlineData(2,64,112,25,0,64,false)]
    [InlineData(2,95,143,25,0,208,true)]
    [InlineData(2,95,0,25,0,95,false)]
    [InlineData(3,64,195,25,0,64,false)]
    [InlineData(3,93,1,25,0,94,false)]
    [InlineData(3,366,192,25,0,367,true)]
    [InlineData(4,64,229,25,0,65,false)]
    [InlineData(4,112,321,25,0,464,true)]
    [InlineData(5,349,537,25,0,350,true)]
    [InlineData(5,588,0,616,229,588,false)]
    [InlineData(5,616,0,25,0,616,false)]
    [InlineData(5,588,0,616,0,589,false)]
    [InlineData(5,616,0,588,0,617,false)]
    public void Rules(int gen,ushort species,int item,ushort other,int held,ushort result,bool consumed)
    {
        var rule=PkhexEngine.TradeRule(gen,species,item,other,held);
        Assert.Equal(result,rule.Species);
        Assert.Equal(consumed,rule.Consume);
    }

    (SourceSlot slot,byte[] data) Party(int gen,ushort id,ushort species,int item=0,bool access=true)
    {
        SaveFile s=gen switch {
            1=>SaveUtil.TryGetSaveFile(Fixture.Make(),out var one)?one:throw new InvalidDataException(),2=>new SAV2(LanguageID.English,GameVersion.GS),
            3=>new SAV3RS(GenerationThreeTests.Make("Ruby",id,species)),
            4=>new SAV4DP(GenerationFourTests.Make("Diamond",trainer:id,species:species)),
            5 when id==2=>new SAV5B2W2(GenerationFiveTests.Make("White 2",trainer:id,species:species)),
            _=>new SAV5BW(GenerationFiveTests.Make("Black",trainer:id,species:species))
        };
        if(s is SAV1 oneSave)oneSave.SetEventFlag(37,access);
        if(s is SAV2 twoSave)twoSave.SetEventFlag(31,access);
        if(s is SAV3 threeSave)threeSave.SetEventFlag(0x801,access);
        s.OT="RED";
        s.TID16=id;
        var p=gen<=2?s.BlankPKM:s.GetPartySlotAtIndex(0);
        p.Species=species;
        p.OriginalTrainerName="RED";
        p.Nickname="TEST";
        p.Move1=33;
        p.HeldItem=item;
        p.CurrentLevel=25;
        p.ResetPartyStats();
        s.SetPartySlotAtIndex(p,0);
        s.SetPartySlotAtIndex(p,1);
        if(gen==2)s.SetBoxSlotAtIndex(p,0,0);
        var data=gen<=2?s.Write().Span[..32768].ToArray():s.Write().ToArray();
        var path=PathOf(id+".sav");
        File.WriteAllBytes(path,data);
        lib.Import(path);
        return (new(lib.Current!.Saves.Last().Info.Id,0,1),data);
    }

    [Theory]
    [InlineData(1,1)]
    [InlineData(2,2)]
    [InlineData(3,3)]
    [InlineData(4,4)]
    [InlineData(5,5)]
    [InlineData(1,2)]
    public void Reciprocal(int gen,int other)
    {
        var (a,first)=Party(gen,1,64);
        var (b,second)=Party(other,2,93);
        var preview=lib.PreviewTrade(a,b);
        Assert.Throws<InvalidOperationException>(()=>lib.Trade(preview,false));
        Assert.All(lib.Current!.Saves,s=>Assert.Null(s.WorkingBytes));
        lib.Trade(preview,true);
        Assert.Throws<InvalidOperationException>(()=>lib.Trade(preview,true));
        lib.Open(PathOf("test.dexarium"),false);
        var saves=lib.Current!.Saves;
        Assert.Equal(first,saves[0].Bytes);
        Assert.Equal(second,saves[1].Bytes);
        Assert.Equal(94,lib.Analyze(saves[0]).Pokemon.Single(m=>m.Box==0 && m.Slot==2).Species);
        Assert.Equal(65,lib.Analyze(saves[1]).Pokemon.Single(m=>m.Box==0 && m.Slot==2).Species);
        Assert.All(lib.Analyze(saves[1]).Dex.Where(d=>d.Species is 64 or 65),d=>Assert.True(d.Seen && d.Owned));
        var entries=lib.Bank.History.Where(h=>h.Action=="Trade").ToArray();
        Assert.Equal(2,entries.Length);
        Assert.Equal(entries[0].TradeId,entries[1].TradeId);
        lib.Trade(lib.PreviewTrade(a with {Slot=2},b with {Slot=2}),true);
        Assert.True(lib.Analyze(lib.Current!.Saves[1]).Dex[64].Owned);
    }

    sealed class FailedWriter:IArchive
    {
        public Collection Open(string path)=>Fixture.Store.Open(path);
        public void Publish(string path,Collection value,string? hash)=>throw new IOException("Injected failure");
    }

    [Fact]
    public void FailedPublication()
    {
        var a=Party(5,1,588).slot;
        var b=Party(5,2,616).slot;
        var path=PathOf("test.dexarium");
        var before=File.ReadAllBytes(path);
        var failing=new Library(new FailedWriter(),new GameBoy(engine,Registry.Default),engine);
        failing.Open(path,false);
        var p=failing.PreviewTrade(a,b);
        Assert.Equal(589,p.Left.Result.Species);
        Assert.Equal(617,p.Right.Result.Species);
        Assert.Throws<IOException>(()=>failing.Trade(p,true));
        Assert.Equal(before,File.ReadAllBytes(path));
        Assert.All(failing.Current!.Saves,s=>Assert.Null(s.WorkingBytes));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void LockedFacilities(int gen)
    {
        var a=Party(gen,1,93,access:false).slot;
        var b=Party(gen,2,64).slot;
        Assert.Throws<InvalidDataException>(()=>lib.PreviewTrade(a,b));
        Assert.All(lib.Current!.Saves,s=>Assert.Null(s.WorkingBytes));
    }

    [Fact]
    public void ConsumeOnlyRequiredItem()
    {
        var a=Party(5,1,349,537).slot;
        var b=Party(5,2,64,229).slot;
        var preview=lib.PreviewTrade(a,b);
        Assert.Equal(350,preview.Left.Result.Species);
        Assert.Null(preview.Left.Result.Observations!.HeldItem);
        Assert.Equal(65,preview.Right.Result.Species);
        Assert.Equal("Everstone",preview.Right.Result.Observations!.HeldItem);
        lib.Trade(preview,true);
    }

    [Fact]
    public void Restrictions()
    {
        var a=Party(1,1,64).slot;
        var b=Party(2,2,200).slot;
        var c=Party(5,3,93).slot;
        Assert.Throws<InvalidOperationException>(()=>lib.PreviewTrade(a,a));
        Assert.Throws<InvalidOperationException>(()=>lib.PreviewTrade(a,b));
        Assert.Throws<InvalidDataException>(()=>lib.PreviewTrade(b,c));
    }
}
