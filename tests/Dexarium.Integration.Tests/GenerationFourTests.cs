using Dexarium.Application;
using Dexarium.Presentation;
using Dexarium.Completion;
using Dexarium.SpriteCatalog;
using Dexarium.Domain;
using Dexarium.SaveAdapters;
using Dexarium.Engine;
using PKHeX.Core;

public class GenerationFourTests : IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string PathOf(string file)=>Path.Combine(dir,file);
    readonly PkhexEngine engine=new();
    readonly GameBoy adapter;
    readonly Library lib;
    readonly Guid bank;
    public GenerationFourTests()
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

    internal static byte[] Make(string game,bool wrapper=false,ushort trainer=123,ushort species=393,byte form=0)
    {
        byte[] image=new byte[524288];
        SAV4 s=game switch {
            "Diamond" or "Pearl"=>new SAV4DP(image),
            "Platinum"=>new SAV4Pt(image),
            _=>new SAV4HGSS(image)
        };
        s.OT="TRAINER";s.TID16=trainer;s.Badges=3;s.Language=2;
        var p=new PK4{Species=species,Form=form,Nickname="PIP",OriginalTrainerName="RED",TID16=123,
            PID=12345,CurrentLevel=25,Move1=33,Language=2,Version=GameVersion.D};
        p.ResetPartyStats();
        s.SetPartySlotAtIndex(p,0);
        s.SetBoxSlotAtIndex(p,2,4);
        int start=s is SAV4HGSS?0xf700:s.General.Length;
        int end=s is SAV4DP?0x1e2e0:s is SAV4Pt?0x1f110:0x21a10;
        foreach(var (offset,size) in new[]{(0,s.General.Length),(start,end-start)})
        {
            var footer=s.Data.Slice(offset+size-20,20);
            BitConverter.GetBytes(size).CopyTo(footer[8..]);
            BitConverter.GetBytes(0x20060623).CopyTo(footer[12..]);
        }
        var raw=s.Write().ToArray();
        Array.Copy(raw,0,raw,0x40000,0x40000);
        // General A, PC B. These two counters are outside the CRC for DP/Pt only.
        raw[s.General.Length-20]=2;
        raw[0x40000+end-20]=2;
        if(s is SAV4HGSS)
        {
            foreach(var (pos,size) in new[]{(0,s.General.Length),(0x40000+start,end-start)})
                BitConverter.GetBytes(Checksums.CRC16_CCITT(raw.AsSpan(pos,size-16))).CopyTo(raw,pos+size-2);
        }
        if(!wrapper)return raw;
        return [..raw,..Enumerable.Repeat((byte)42,106),.."|-DESMUME SAVE-|"u8];
    }

    [Theory]
    [InlineData("Diamond","ds-dp",0xc100)]
    [InlineData("Pearl","ds-dp",0xc100)]
    [InlineData("Platinum","ds-pt",0xcf2c)]
    [InlineData("HeartGold","ds-hgss",0xf700)]
    [InlineData("SoulSilver","ds-hgss",0xf700)]
    public void IndependentBlocksAndFooter(string game,string format,int start)
    {
        var bytes=Make(game,true);
        File.WriteAllBytes(PathOf("copy.dsv"),bytes);
        lib.Import(PathOf("copy.dsv"));
        var save=lib.Current!.Saves.Single();
        var id=save.Info.Id;
        Assert.Equal(format,save.Info.Format);
        lib.Label(save,game);
        var report=lib.Analyze(Save(id));
        Assert.Equal(493,report.Dex.Length);
        Assert.True(report.Dex[392].Owned);
        Assert.Equal(2,report.Pokemon.Length);
        Assert.All(lib.ScanLegality(Save(id)),e=>Assert.NotEqual(LegalityStatus.Unavailable,e.Result.Status));
        var slot=new SourceSlot(id,0,1);
        lib.AcceptEdit(lib.PreviewEdit(lib.EditSlot(slot),new Dictionary<string,string>{{"nickname","BUB"},{"dv0","20"}}));
        Assert.Equal("BUB",lib.Analyze(Save(id)).Pokemon.First().Nickname);
        lib.AcceptEdit(lib.PreviewUndo(lib.EditSlot(slot)));
        var member=Deposit(id);
        Assert.Single(lib.Analyze(Save(id)).Pokemon);
        var plan=lib.PreviewTransfer(member,id,3,true);
        Assert.True(plan.Compatible,plan.Blocked);
        lib.Transfer(plan);
        lib.Open(PathOf("test.dexarium"),false);
        lib.ExportWorking(id,PathOf("out.dsv"));
        var output=File.ReadAllBytes(PathOf("out.dsv"));
        Assert.Equal(bytes,Save(id).Bytes);
        Assert.Equal(bytes[524288..],output[524288..]);
        Assert.Equal(bytes[start..(0x40000+start)],output[start..(0x40000+start)]);
        Assert.Equal(1,adapter.Read(output).Pokemon.Last().Slot);
        Assert.True(SaveUtil.TryGetSaveFile(output,out var parsed));
        Assert.True(parsed!.ChecksumsValid);
    }

    [Fact]
    public void Corruption()
    {
        var raw=Make("Diamond",true);
        raw[^1]^=1;
        Assert.Throws<InvalidDataException>(()=>adapter.Read(raw));
        raw[^1]^=1;
        raw[0x40000+0xc111]^=1;
        Assert.Throws<InvalidDataException>(()=>adapter.Read(raw));
    }

    [Theory]
    [InlineData(0,"pk4")]
    [InlineData(3,"ek4")]
    public void Standalone(int box,string ext)
    {
        var input=Make("Platinum");
        var a=adapter.Read(input);
        var slot=adapter.ReadSlot(input,a,a.Pokemon.Single(m=>m.Box==box));
        var pk=engine.ExportFourth(slot.Format,slot.Bytes);
        string path=PathOf("input."+ext);
        File.WriteAllBytes(path,ext=="pk4"?pk:slot.Bytes);
        var candidate=lib.Standalone(path);
        lib.DepositBatch([new(candidate)],bank);
        var r=Assert.Single(lib.Bank.Representations);
        var folder=lib.ExportBatch([r.Id],true,dir);
        Assert.Equal(pk,File.ReadAllBytes(Directory.GetFiles(folder,"*.pk4").Single()));
        var encrypted=lib.ExportBatch([r.Id],false,dir,true);
        Assert.Equal(slot.Bytes,File.ReadAllBytes(Directory.GetFiles(encrypted,"*.ek4").Single()));
        var draft=lib.EditBank(r.PokemonId);
        lib.AcceptEdit(lib.PreviewEdit(draft,new Dictionary<string,string>{{"nickname","BUB"}}));
        Assert.NotEqual(LegalityStatus.Unavailable,lib.PreviewFix(r.PokemonId,Repair.Moves).Before.Status);
        lib.AcceptEdit(lib.PreviewUndo(lib.EditBank(r.PokemonId)));
        pk[48]^=1;
        Assert.Throws<InvalidDataException>(()=>engine.InspectFourth("pk4",pk));
    }

    [Fact]
    public void ArchiveMigration()
    {
        var source=Import(GenerationThreeTests.Make("Ruby"),"Ruby");
        var target=Import(Make("Diamond"),"Diamond");
        var member=Deposit(source);
        var original=lib.Bank.Representations.Single(x=>x.PokemonId==member);
        var plan=lib.PreviewTransfer(member,target,1);
        Assert.True(plan.Compatible,plan.Blocked);
        Assert.Contains("Pal Park",plan.Warning);
        lib.Transfer(plan);
        var rep=lib.Bank.Representations.Single(x=>x.ParentId==original.Id);
        var result=new PK4(engine.ExportFourth(rep.Format.Id,lib.Bank.Binaries[rep.Sha256]));
        Assert.Equal(Locations.Transfer3,result.MetLocation);
        Assert.Equal(25,result.Species);
        Assert.Equal(original.Sha256,Digest.Hash(lib.Bank.Binaries[original.Sha256]));
        lib.MoveFromSave([member],bank);
        Assert.False(lib.PreviewTransfer(member,source,1).Compatible);
    }

    [Fact]
    public void FormCompatibility()
    {
        var source=Import(Make("Platinum",species:479,form:1),"Platinum");
        var dp=Import(Make("Pearl",trainer:222),"Pearl");
        var hg=Import(Make("HeartGold",trainer:333),"HeartGold");
        var member=Deposit(source);
        var before=File.ReadAllBytes(PathOf("test.dexarium"));
        Assert.False(lib.PreviewTransfer(member,dp,1).Compatible);
        Assert.Equal(before,File.ReadAllBytes(PathOf("test.dexarium")));
        var plan=lib.PreviewTransfer(member,hg,1);
        Assert.True(plan.Compatible,plan.Blocked);
        lib.Transfer(plan);
        Assert.Equal(479,lib.Analyze(Save(hg)).Pokemon.Single(m=>m.Box==1).Species);
    }

    [Fact]
    public void PartyTransferAndLastMemberProtection()
    {
        var input=Make("HeartGold");
        var source=Import(input,"HeartGold");
        var target=Import(Make("Platinum",trainer:321),"Platinum");
        var last=lib.WorkingSource(source).Single(c=>c.Source!.Box==0);
        var before=File.ReadAllBytes(PathOf("test.dexarium"));
        Assert.Throws<InvalidOperationException>(()=>lib.MoveFromSave([last.Capture!.Value],bank));
        Assert.Equal(before,File.ReadAllBytes(PathOf("test.dexarium")));
        var member=Deposit(source);
        var plan=lib.PreviewTransfer(member,target,0);
        Assert.True(plan.Compatible,plan.Blocked);
        lib.Transfer(plan);
        var result=Save(target).WorkingBytes!;
        Assert.True(SaveUtil.TryGetSaveFile(result,out var parsed));
        Assert.Equal(2,parsed!.PartyCount);
        Assert.Equal(393,parsed.GetPartySlotAtIndex(1).Species);
        Assert.Equal(Save(target).Bytes[0xcf2c..],result[0xcf2c..]);
        Assert.Equal(input,Save(source).Bytes);
    }

    [Fact]
    public void BlocksMigrationOfHiddenMachineMoves()
    {
        var input=GenerationThreeTests.Make("Emerald");
        var report=adapter.Read(input);
        var (format,data)=adapter.ReadSlot(input,report,report.Pokemon.Last());
        var pk=new PK3(engine.ExportThird(format,data));
        pk.Move1=57;
        pk.RefreshChecksum();
        pk.WriteEncryptedDataStored(data);
        Assert.Throws<InvalidDataException>(()=>engine.PrepareFourth(new(format,3),data,"ds-pt",false));
    }

    [Fact]
    public void RejectsBadGeneralChecksumAndMissingDsvFooter()
    {
        var input=Make("Diamond");
        var path=PathOf("wrong.dsv");
        File.WriteAllBytes(path,input);
        Assert.Throws<InvalidDataException>(()=>lib.Import(path));
        input[0x1234]^=1;
        Assert.Throws<InvalidDataException>(()=>adapter.Read(input));
        Assert.Empty(lib.Current!.Saves);
    }
}
