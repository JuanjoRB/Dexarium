using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.SaveAdapters;
using PKHeX.Core;

public class EditorTests:IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    readonly PkhexEngine engine=new();
    readonly Library lib;
    string Archive=>Path.Combine(dir,"edits.dexarium");
    readonly Guid box;
    public EditorTests()
    {
        lib=new(Fixture.Store,new GameBoy(engine,Registry.Default),engine);
        lib.Open(Archive,true);
        box=lib.CreateBox("Home");
    }
    public void Dispose()=>Directory.Delete(dir,true);
    Guid Import(string name,byte[] raw)
    {
        var path=Path.Combine(dir,name+".sav");
        File.WriteAllBytes(path,raw);
        lib.Import(path);
        return lib.Current!.Saves.Single(s=>s.Info.Filename==name+".sav").Info.Id;
    }
    static byte[] Second(bool crystal=false)
    {
        var save=new SAV2(LanguageID.English,crystal?GameVersion.C:GameVersion.GS){OT="JO",TID16=321};
        PK2 Make(ushort id)=>new(){Species=id,Nickname="BUD",OriginalTrainerName="JO",TID16=321,
            CurrentLevel=10,Move1=33,IV_ATK=12,EV_DEF=49};
        save.SetPartySlotAtIndex(Make(1),0);
        save.SetBoxSlotAtIndex(Make(25),0,0);
        return save.Write().Span[..32768].ToArray();
    }
    Original Save(Guid id)=>lib.Current!.Saves.Single(s=>s.Info.Id==id);
    static Dictionary<string,string> Name(string name)=>new(){{"nickname",name}};

    [Theory]
    [InlineData(1,0)]
    [InlineData(1,1)]
    [InlineData(1,7)]
    [InlineData(2,0)]
    [InlineData(2,1)]
    [InlineData(3,0)]
    [InlineData(3,1)]
    public void ReopenAndUndo(int game,int area)
    {
        var bytes=game==1?Fixture.Make(true):Second(game==3);
        var id=Import("game",bytes);
        var slot=new SourceSlot(id,area,1);
        var before=File.ReadAllBytes(Archive);
        var draft=lib.EditSlot(slot);
        Assert.Equal(game==3,draft.Sheet.Fields.Any(f=>f.Key=="met"));
        Assert.Equal(game!=1,draft.Sheet.Fields.Any(f=>f.Key=="item"));
        Assert.Equal(game==1 || area==0,draft.Sheet.Fields.Any(f=>f.Key=="hp"));
        var other=lib.WorkingSource(id).Where(c=>c.Source!=slot).Select(c=>c.Hash).ToArray();
        var preview=lib.PreviewEdit(draft,new Dictionary<string,string>{{"nickname","SAGE"},{"level","16"},
            {"trainer","ASH"},{"tid","42"},{"dv1","9"},{"ev4","502"},{"move0","33"},{"up0","2"}});
        Assert.Equal(before,File.ReadAllBytes(Archive));
        Assert.Contains(preview.Changes,c=>c.Field=="Nickname" && c.After=="SAGE");
        lib.AcceptEdit(preview);
        Assert.Throws<InvalidOperationException>(()=>lib.AcceptEdit(preview));
        lib.Open(Archive,false);
        Assert.Equal(bytes,Save(id).Bytes);
        Assert.Equal(bytes,File.ReadAllBytes(Path.Combine(dir,"game.sav")));
        Assert.Equal("SAGE",lib.Analyze(Save(id)).Pokemon.Single(m=>m.Box==area).Nickname);
        Assert.Equal(other,lib.WorkingSource(id).Where(c=>c.Source!=slot).Select(c=>c.Hash));
        Assert.Equal("16",lib.EditSlot(slot).Sheet.Fields.Single(f=>f.Key=="level").Value);
        lib.AcceptEdit(lib.PreviewUndo(lib.EditSlot(slot)));
        lib.Open(Archive,false);
        Assert.Null(Save(id).WorkingBytes);
        Assert.Contains(lib.Bank.History,h=>h.Action==CollectionData.WorkingUndo);
    }

    [Fact]
    public void IndependentCopiesAndRelease()
    {
        var id=Import("red",Fixture.Make());
        var item=lib.WorkingSource(id).Last();
        var member=lib.DepositBatch([new(item)],box).Single();
        lib.AcceptEdit(lib.PreviewEdit(lib.EditBank(member),Name("BANK")));
        Assert.Null(Save(id).WorkingBytes);
        lib.AcceptEdit(lib.PreviewEdit(lib.EditSlot(item.Source!),Name("SAVE")));
        Assert.Equal("BANK",lib.EditBank(member).Sheet.Details.Nickname);
        lib.Release([member]);
        lib.Open(Archive,false);
        Assert.Equal("SAVE",lib.EditSlot(item.Source!).Sheet.Details.Nickname);
        lib.MoveFromSave([member],box);
        Assert.Equal("SAVE",lib.EditBank(member).Sheet.Details.Nickname);
    }

    [Fact]
    public void TransferAndWithdrawEditedArrival()
    {
        var id=Import("red",Fixture.Make());
        var destination=Import("gold",Second());
        var member=lib.WorkingSource(id).Last().Capture!.Value;
        lib.MoveFromSave([member],box);
        lib.Transfer(lib.PreviewTransfer(member,destination,1));
        var slot=new SourceSlot(destination,1,2);
        lib.AcceptEdit(lib.PreviewEdit(lib.EditSlot(slot),Name("ARRIVED")));
        lib.Open(Archive,false);
        Assert.Equal("ARRIVED",lib.EditSlot(slot).Sheet.Details.Nickname);
        lib.MoveFromSave([member],box);
        Assert.Equal("ARRIVED",lib.EditBank(member).Sheet.Details.Nickname);
    }

    [Fact]
    public void StandaloneDvsMovesAndUndo()
    {
        var p=new PK1(false){Species=1,Nickname="BUD",OriginalTrainerName="RED",CurrentLevel=5,Move1=165,TID16=12345};
        p.ResetPartyStats();
        var original=PokeList1.WrapSingle(p);
        var id=lib.DepositBatch([new(new("bud.pk1",new("pk1-int",1),new(),original))],box).Single();
        var start=lib.EditBank(id);
        var fix=lib.PreviewEditorFix(start,Repair.Moves);
        Assert.NotEmpty(fix.Changes);
        var draft=lib.PreviewEdit(fix,new Dictionary<string,string>{{"species","25"},{"shiny","1"},{"move0","85"}});
        Assert.True(draft.Sheet.Details.Shiny);
        Assert.Equal("25",draft.Sheet.Details.Species);
        Assert.Equal("15",draft.Sheet.Fields.Single(x=>x.Key=="pp0").Value);
        lib.AcceptEdit(draft);
        lib.Open(Archive,false);
        lib.AcceptEdit(lib.PreviewUndo(lib.EditBank(id)));
        Assert.Equal(Digest.Hash(original),lib.Bank.Representations.Single(r=>r.Id==lib.Bank.Pokemon.Single().Preferred).Sha256);
    }

    [Fact]
    public void CrystalOriginItemAndGenderSurviveReopen()
    {
        var id=Import("crystal",Second(true));
        var slot=new SourceSlot(id,1,1);
        var initial=lib.EditSlot(slot);
        var item=initial.Sheet.Fields.Single(f=>f.Key=="item").Options!.First(o=>o.Value!=0);
        var gender=initial.Sheet.Fields.Single(f=>f.Key=="gender").Value=="0"?"1":"0";
        var draft=lib.PreviewEdit(initial,new Dictionary<string,string>{
            {"gender",gender},{"item",item.Value.ToString()},{"location","2"},{"time","1"},{"otGender","1"},
            {"met","5"},{"friendship","211"},{"strain","3"},{"days","4"}});
        lib.AcceptEdit(draft);
        lib.Open(Archive,false);
        var actual=lib.EditSlot(slot).Sheet.Fields.ToDictionary(f=>f.Key,f=>f.Value);
        Assert.Equal(gender,actual["gender"]);
        Assert.Equal("211",actual["friendship"]);
        Assert.Equal("3",actual["strain"]);
        Assert.Equal("4",actual["days"]);
        Assert.Equal("1",actual["otGender"]);
        Assert.Equal("2",actual["location"]);
        Assert.Equal(item.Value.ToString(),actual["item"]);
        Assert.Contains(draft.Changes,c=>c.Field=="Met location" && c.After=="Route 29");
    }

    [Fact]
    public void FormDvsAndUnsupportedSlots()
    {
        var p=new PK2(false){Species=201,Nickname="UNOWN",OriginalTrainerName="RED",CurrentLevel=12,
            Move1=237,IV_DEF=1};
        var single=PokeList2.WrapSingle(p);
        byte[] raw=[single[1],..single.AsSpan(3,32),..single.AsSpan(single.Length-22)];
        var result=engine.EditEntity("gb2-int-box",raw,false,new Dictionary<string,string>{{"form","25"}});
        Assert.Equal("z",engine.InspectEntity("gb2-int-box",result,false).Details.Form);
        Assert.Throws<ArgumentException>(()=>engine.EditEntity("gb2-int-box",raw,false,
            new Dictionary<string,string>{{"form","25"},{"shiny","1"}}));
        raw[0]=0xFD;
        Assert.Throws<InvalidDataException>(()=>engine.InspectEntity("gb2-int-box",raw,false));
    }

    [Fact]
    public void WorkingUndoMustFollowTheVersionChain()
    {
        var id=Import("test",Second());
        var slot=new SourceSlot(id,0,1);
        lib.AcceptEdit(lib.PreviewEdit(lib.EditSlot(slot),Name("ONE")));
        lib.AcceptEdit(lib.PreviewEdit(lib.EditSlot(slot),Name("TWO")));
        var graph=lib.Bank.ForAppend();
        graph.History[^1]=graph.History[^1] with {Action=CollectionData.WorkingUndo};
        Assert.Throws<InvalidDataException>(()=>graph.Validate(lib.Current!.AllSaves));
        lib.AcceptEdit(lib.PreviewUndo(lib.EditSlot(slot)));
        Assert.Equal("ONE",lib.EditSlot(slot).Sheet.Details.Nickname);
        lib.AcceptEdit(lib.PreviewUndo(lib.EditSlot(slot)));
        Assert.Null(Save(id).WorkingBytes);
    }

    sealed class Broken:IArchive
    {
        public Collection Open(string path)=>Fixture.Store.Open(path);
        public void Publish(string path,Collection value,string? hash)=>throw new IOException();
    }

    [Fact]
    public void BadInputAndFailedWriteLeaveArchiveUntouched()
    {
        var id=Import("red",Fixture.Make());
        var slot=new SourceSlot(id,1,1);
        var before=File.ReadAllBytes(Archive);
        var edit=lib.EditSlot(slot);
        Assert.Throws<ArgumentException>(()=>lib.PreviewEdit(edit,Name("TOO MANY LETTERS")));
        Assert.Throws<ArgumentException>(()=>lib.PreviewEdit(edit,new Dictionary<string,string>{{"item","5"}}));
        var failed=new Library(new Broken(),new GameBoy(engine,Registry.Default),engine);
        failed.Open(Archive,false);
        var preview=failed.PreviewEdit(failed.EditSlot(slot),Name("SAGE"));
        Assert.Throws<IOException>(()=>failed.AcceptEdit(preview));
        Assert.Equal(before,File.ReadAllBytes(Archive));
        Assert.Null(failed.Current!.Saves.Single().WorkingBytes);
    }
}
