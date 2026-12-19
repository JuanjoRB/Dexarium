using Dexarium.Application;
using Dexarium.Presentation;
using Dexarium.Completion;
using Dexarium.SpriteCatalog;
using Dexarium.Domain;
using Dexarium.SaveAdapters;
using Dexarium.Engine;
using PKHeX.Core;

public class GenerationThreeTests : IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string PathOf(string file)=>Path.Combine(dir,file);
    readonly PkhexEngine engine=new();
    readonly GameBoy adapter;
    readonly Library lib;
    readonly Guid bank;
    public GenerationThreeTests()
    {
        adapter=new(engine,Registry.Default);
        lib=new(Fixture.Store,adapter,engine);
        lib.Open(PathOf("test.dexarium"),true);
        bank=lib.CreateBox("Transfers");
    }
    public void Dispose()=>Directory.Delete(dir,true);
    Guid Import(byte[] data,string title)
    {
        File.WriteAllBytes(PathOf(title+".sav"),data);
        lib.Import(PathOf(title+".sav"));
        var save=lib.Current!.Saves.Last();
        lib.Label(save,title);
        return save.Info.Id;
    }
    Original Save(Guid id)=>lib.Current!.Saves.Single(s=>s.Info.Id==id);
    Guid Deposit(Guid save)
    {
        var id=lib.WorkingSource(save).First(c=>c.Source!.Box>0).Capture!.Value;
        lib.MoveFromSave([id],bank);
        return id;
    }

    internal static byte[] Make(string game,ushort trainer=123,ushort species=25)
    {
        SAV3 s=game switch {"Emerald"=>new SAV3E(false),"Ruby" or "Sapphire"=>new SAV3RS(false),_=>new SAV3FRLG(false)};
        s.OT="TRAINER";s.TID16=trainer;s.SID16=445;s.Badges=3;
        var p=new PK3{Species=species,Nickname="PIKA",OriginalTrainerName="RED",TID16=123,PID=12345,CurrentLevel=25,Move1=85,Language=2,Version=GameVersion.E};
        p.ResetPartyStats();s.SetPartySlotAtIndex(p,0);s.SetBoxSlotAtIndex(p,2,4);s.SetCaught(species,false);s.SetSeen(25,true);s.SetCaught(25,true);
        if(s is SAV3E)s.Small[0x900]=1;s.Small[0xac]=s is SAV3RS?(byte)0:s is SAV3E?(byte)55:(byte)1;
        var raw=new byte[131072];
        for(int i=0;i<28;i++){var sec=raw.AsSpan(i*4096+4084);sec[0]=(byte)(i%14);BitConverter.GetBytes(0x08012025u).CopyTo(sec[4..]);}
        s.WriteBothSaveSlots(raw);

        // Rotate the newest copy. Leave a different trainer in the inactive copy.
        for(int i=0;i<14;i++)
        {
            int pos=(14+(i+3)%14)*4096;
            Array.Copy(raw,i*4096,raw,pos,4096);
            raw[pos+4092]=4;
        }
        raw[10]^=1;
        BitConverter.GetBytes(Checksums.CheckSum32(raw.AsSpan(0,3968))).CopyTo(raw,4086);
        raw[^10]=48;
        return raw;
    }

    [Theory]
    [InlineData("Ruby","gba-rs")]
    [InlineData("Sapphire","gba-rs")]
    [InlineData("Emerald","gba-e")]
    [InlineData("FireRed","gba-frlg")]
    [InlineData("LeafGreen","gba-frlg")]
    public void ArchiveRoundTrip(string game,string family)
    {
        byte[] bytes=[42,17,..Make(game),7,8,9];
        var report=adapter.Read(bytes);
        Assert.Equal(family,report.Format);
        Assert.Equal(123,report.TrainerId);
        Assert.Equal(386,report.Dex.Length);
        Assert.Equal(3,report.Badges);
        var id=Import(bytes,game);
        Assert.All(lib.ScanLegality(Save(id)),x=>Assert.NotEqual(LegalityStatus.Unavailable,x.Result.Status));
        var slot=new SourceSlot(id,3,5);
        var preview=lib.PreviewEdit(lib.EditSlot(slot),new Dictionary<string,string>{{"nickname","SPARK"},{"dv5","18"}});
        lib.AcceptEdit(preview);
        Assert.Equal("SPARK",lib.Analyze(Save(id)).Pokemon.Last().Nickname);
        lib.AcceptEdit(lib.PreviewUndo(lib.EditSlot(slot)));
        var member=Deposit(id);
        var plan=lib.PreviewTransfer(member,id,3,true);
        Assert.True(plan.Compatible,plan.Blocked);
        lib.Transfer(plan);
        lib.Open(PathOf("test.dexarium"),false);
        Assert.Equal(1,lib.Analyze(Save(id)).Pokemon.Last().Slot);
        lib.ExportWorking(id,PathOf("out.sav"));
        var output=File.ReadAllBytes(PathOf("out.sav"));
        Assert.Equal(bytes,Save(id).Bytes);
        Assert.Equal(bytes[..(2+14*4096)],output[..(2+14*4096)]);
        Assert.Equal(bytes[(2+28*4096)..],output[(2+28*4096)..]);
        Assert.Equal(output,Save(id).WorkingBytes);
    }

    [Fact]
    public void HalfSizeAndCorruption()
    {
        var raw=Make("Emerald")[..65536];
        Assert.Equal(2,adapter.Read(raw).Pokemon.Length);
        raw[4196]^=1;
        Assert.Throws<InvalidDataException>(()=>adapter.Read(raw));
    }

    [Fact]
    public void TransferBetweenFamilies()
    {
        var source=Import(Make("Ruby"),"Ruby");
        var target=Import(Make("LeafGreen",222),"LeafGreen");
        var member=Deposit(source);
        var plan=lib.PreviewTransfer(member,target,0);
        Assert.True(plan.Compatible,plan.Blocked);
        lib.Transfer(plan);
        Assert.Equal(2,lib.Analyze(Save(target)).Pokemon.Count(m=>m.Box==0));
        Assert.Single(lib.Analyze(Save(source)).Pokemon);
    }

    [Theory]
    [InlineData(0,"pk3")]
    [InlineData(3,"ek3")]
    public void Standalone(int box,string ext)
    {
        var input=Make("Emerald");
        var a=adapter.Read(input);
        var slot=adapter.ReadSlot(input,a,a.Pokemon.Single(m=>m.Box==box));
        var pk=engine.ExportThird(slot.Format,slot.Bytes);
        string path=PathOf("input."+ext);
        File.WriteAllBytes(path,ext=="pk3"?pk:slot.Bytes);
        var candidate=lib.Standalone(path);
        lib.DepositBatch([new(candidate)],bank);
        var r=Assert.Single(lib.Bank.Representations);
        var folder=lib.ExportBatch([r.Id],true,dir);
        Assert.Equal(pk,File.ReadAllBytes(Directory.GetFiles(folder,"*.pk3").Single()));
        var changed=engine.EditEntity(ext,candidate.Bytes,false,new Dictionary<string,string>{{"nickname","CHIP"}});
        Assert.Equal(pk.Length,changed.Length);
        Assert.Equal("CHIP",engine.InspectThird(ext,changed).Nickname);
        changed[55]^=1;
        Assert.Throws<InvalidDataException>(()=>engine.InspectThird(ext,changed));
    }

    [Fact]
    public void RollbackAndBlockedRoutes()
    {
        var input=Make("FireRed");
        var id=Import(input,"FireRed");
        var before=File.ReadAllBytes(PathOf("test.dexarium"));
        var party=lib.WorkingSource(id).Single(x=>x.Source!.Box==0);
        Assert.Throws<InvalidOperationException>(()=>lib.MoveFromSave([party.Capture!.Value],bank));
        Assert.Equal(before,File.ReadAllBytes(PathOf("test.dexarium")));
        Assert.Throws<InvalidDataException>(()=>engine.Prepare(new("gb2-int-box",2),new byte[55],3,false));
        var pc=lib.WorkingSource(id).Single(x=>x.Source!.Box>0);
        Assert.Throws<InvalidOperationException>(()=>adapter.Compose(Save(id),new Dictionary<SourceSlot,string>(),[new(3,pc.Bytes,5)]));
        Assert.Equal(input,Save(id).Bytes);
    }

    [Fact]
    public void NationalRegistrationAndSpeciesOwnershipAreIndependent()
    {
        var id=Import(Make("Emerald",123,282),"Emerald");
        var vm=new Workspace(lib,new Kanto(),new Catalog());
        vm.Open(PathOf("test.dexarium"),false);
        var dex=vm.CollectionDex(DexMode.National).Filter().ToDictionary(r=>r.Species.Number);
        Assert.True(dex[25].Registered);
        Assert.False(dex[25].Owned);
        Assert.True(dex[282].Owned);
        Assert.False(dex[282].Registered);
        Assert.Equal("Gardevoir",dex[282].Species.Name);
        var member=Deposit(id);
        var draft=lib.EditBank(member);
        var preview=lib.PreviewEdit(draft,new Dictionary<string,string>{{"nickname","LUNA"},{"ev5","200"}});
        lib.AcceptEdit(preview);
        var fix=lib.PreviewFix(member,Repair.Moves);
        Assert.NotEqual(LegalityStatus.Unavailable,fix.Before.Status);
        Assert.False(fix.CanRebuild);
        Assert.Equal("LUNA",lib.EditBank(member).Sheet.Fields.Single(f=>f.Key=="nickname").Value);
    }

    [Fact]
    public void SparseRecordStraddlingSectorsKeepsOriginalCoordinates()
    {
        var input=Make("Sapphire");
        var report=adapter.Read(input);
        var data=adapter.ReadSlot(input,report,report.Pokemon.Last()).Bytes;
        var id=Guid.NewGuid();
        var source=new Original(new(id,"test.sav",null,report.Format,report.Trainer,report.TrainerId,Digest.Hash(input)),input);
        // Global slot 50 starts at byte 3924 of storage and ends in the next logical block.
        var added=adapter.Compose(source,new Dictionary<SourceSlot,string>(),[new(2,data,20)]);
        var check=adapter.Read(added);
        Assert.Equal(data,adapter.ReadSlot(added,check,check.Pokemon.Single(m=>m.Box==2 && m.Slot==20)).Bytes);
        Assert.Contains(check.Pokemon,m=>m.Box==3 && m.Slot==5);
        Assert.Equal(input,adapter.Compose(source with {Bytes=added},
            new Dictionary<SourceSlot,string>{{new(id,2,20),Digest.Hash(data)}},[]));
    }
}
