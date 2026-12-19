using System.Text.Json;
using Dexarium.SpriteCatalog;
using Dexarium.Engine;
using Dexarium.Domain;
using PKHeX.Core;

public class BankSpriteTests : IDisposable
{
    sealed class InstalledPackAttribute : FactAttribute
    {
        public InstalledPackAttribute()
        {
            if(Environment.GetEnvironmentVariable("DEXARIUM_TEST_SPRITES")==null)
                Skip="Set DEXARIUM_TEST_SPRITES to the installed PokeAPI pack.";
        }
    }

    [InstalledPack]
    public void InstalledFrontCoverage()
    {
        var catalog=new Catalog(Environment.GetEnvironmentVariable("DEXARIUM_TEST_SPRITES"));
        Assert.Equal(3402,catalog.Count);
        foreach(bool shiny in new[]{false,true})
        {
            for(int species=1;species<=1025;species++)
            {
                var image=catalog.GetSprite(species,shiny:shiny);
                Assert.Equal(species,image.Asset.Species);
                Assert.Equal(shiny,image.Asset.Shiny);
                Assert.Equal((96,96),(image.Width,image.Height));
            }
            Assert.Equal("b",catalog.GetSprite(201,"b",shiny).Asset.Form);
            Assert.Equal("mega-y",catalog.GetSprite(6,"mega-y",shiny).Asset.Form);
            Assert.Equal("attack",catalog.GetSprite(386,"attack",shiny).Asset.Form);
            Assert.Equal("Female",catalog.GetSprite(916,shiny:shiny,gender:"Female").Asset.Gender);
            Assert.Equal(0,catalog.GetSprite(1007,"gliding-build",shiny).Asset.Species);
        }
        Assert.Same(catalog.GetSprite(3,"mega",true),catalog.GetSprite(3,"mega",true,gender:"Female"));
        Assert.Equal(0,catalog.GetSprite(25,orientation:Orientation.Back).Asset.Species);
    }

    [InstalledPack]
    public void ContextFormsResolveAcrossPresentationPaths()
    {
        var catalog=new Catalog(Environment.GetEnvironmentVariable("DEXARIUM_TEST_SPRITES"));
        var engine=new PkhexEngine();
        var cases=new (ushort Species,byte Form,int Generation,string Expected)[]{
            (777,1,7,"totem"),(20,2,7,"totem-alola"),(778,2,7,"totem-disguised"),
            (25,1,6,"rock-star"),(25,1,7,"original-cap"),(25,4,6,"phd"),
            (718,2,7,"10-power-construct"),(774,8,7,"orange"),(741,2,7,"pau"),
            (649,1,5,"douse"),(172,1,4,"spiky-eared"),(386,1,4,"attack"),
            (201,1,4,"b"),(201,0,4,"a")
        };
        foreach(var entry in cases)
        foreach(bool shiny in new[]{false,true}){
            PKM p=entry.Generation switch{4=>new PK4(),5=>new PK5(),6=>new PK6(),_=>new PK7()};
            p.Species=entry.Species;p.Form=entry.Form;p.Version=entry.Generation switch{
                4=>GameVersion.HG,5=>GameVersion.B2,6=>GameVersion.AS,_=>GameVersion.UM};
            p.EncryptionConstant=1234;p.Language=2;p.RefreshChecksum();
            var bytes=new byte[p.SIZE_STORED];p.WriteDecryptedDataStored(bytes);
            string format="pk"+entry.Generation;
            var attributes=entry.Generation switch {
                4=>engine.InspectFourth(format,bytes),5=>engine.InspectFifth(format,bytes),
                6=>engine.InspectSixth(format,bytes),_=>engine.InspectSeventh(format,bytes)};
            // Save/inspector observations and Bank's representation-derived key agree.
            Assert.Equal(entry.Expected,attributes.Form);
            Assert.Equal(attributes.Form,engine.StoredForm(format,bytes));
            var observed=catalog.GetSprite(entry.Species,attributes.Form,shiny,gender:"Male");
            Assert.Equal(entry.Expected,observed.Asset.Form);
            Assert.Equal(entry.Species,observed.Asset.Species);
            Assert.Equal(shiny,observed.Asset.Shiny);
            Assert.Same(observed,catalog.GetSprite(entry.Species,entry.Expected,shiny));
        }
        // Registry entries are what Pokédex detail sends to Workspace.Sprite.
        foreach(var id in new[]{172,550,649,718,741,774}){
            foreach(var form in engine.SpeciesList[id-1].Forms){
                var image=catalog.GetSprite(id,form.SpriteKey);
                Assert.Equal(id,image.Asset.Species);
            }
        }
        Assert.Same(catalog.GetSprite(777,"totem"),catalog.GetSprite(777,"1"));
        Assert.Equal(0,catalog.GetSprite(25,"1").Asset.Species); // ambiguous across generations
        Assert.Equal(0,catalog.GetSprite(777,"unknown").Asset.Species);
        Assert.Equal(0,catalog.GetSprite(777,"totem",orientation:Orientation.Back).Asset.Species);
        Assert.NotEqual(catalog.GetSprite(25,gender:"Male").Asset.Sha256,catalog.GetSprite(25,gender:"Female").Asset.Sha256);
        Assert.Same(catalog.GetSprite(664,"polar"),catalog.GetSprite(664,"icy-snow"));
        Assert.Equal("polar",SpriteNames.Canonical(664,"polar",visualAliases:false));
    }

    [Fact]
    public void LegacyBankAttributesAreResolvedFromBytesWithoutArchiveChanges()
    {
        var engine=new PkhexEngine();
        var library=new Dexarium.Application.Library(Fixture.Store,Fixture.Adapter,engine);
        string path=Path.Combine(dir,"legacy.dexarium");
        library.Open(path,true);
        var box=library.CreateBox("Sprites");
        var p=new PK6{Species=25,Form=1,Version=GameVersion.AS,EncryptionConstant=1234};
        p.RefreshChecksum();
        var bytes=new byte[232];p.WriteDecryptedDataStored(bytes);
        library.DepositBatch([new Dexarium.Application.Deposit(new Dexarium.Application.Candidate("cosplay.pk6",
            new("pk6",6),engine.InspectSixth("pk6",bytes),bytes))],box);
        var graph=library.Bank;
        var rep=graph.Representations.Single();
        // Simulate attributes written by the former Gen9a-based resolver.
        graph.Representations[0]=rep with {Attributes=rep.Attributes with {Form="original-cap"}};
        var previous=File.ReadAllBytes(path);
        var model=new Dexarium.Presentation.BankModel(library);
        var entry=Assert.Single(model.Entries());
        Assert.Equal("rock-star",entry.A.Form);
        Assert.Equal("rock-star",entry.Details.A.Form);
        Assert.Equal("original-cap",graph.Representations[0].Attributes.Form);
        Assert.Equal(bytes,graph.Binaries[rep.Sha256]);
        Assert.Equal(previous,File.ReadAllBytes(path));
        Assert.Equal(entry.A.Form,Assert.Single(model.Entries()).A.Form);
    }

    [Fact]
    public void AliasesKeepPaletteOrientationAndCustomPackPrecedence()
    {
        var pack=Pack(Base with {Species=777,Form="totem"},Base with {Id="shiny",Species=777,Form="totem",Shiny=true},
            Base with {Id="back",Species=777,Form="totem",Orientation=Orientation.Back},
            Base with {Id="custom",Species=777,Form="Large"});
        Assert.Equal("custom",pack.GetSprite(777,"Large").Asset.Id);
        Assert.Equal("base",pack.GetSprite(777,"1").Asset.Id);
        Assert.Equal("shiny",pack.GetSprite(777,"1",true).Asset.Id);
        Assert.Equal("back",pack.GetSprite(777,"1",orientation:Orientation.Back).Asset.Id);
        Assert.Equal(0,pack.GetSprite(777,"1",true,Orientation.Back).Asset.Species);
        Assert.Equal(0,pack.GetSprite(777,"2").Asset.Species);
    }

    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    readonly Sprite pixel=new Catalog().GetSprite(0);
    Asset Base=>pixel.Asset with {Species=1,Id="base"};
    public void Dispose()=>Directory.Delete(dir,true);
    Catalog Pack(params Asset[] assets)
    {
        File.WriteAllBytes(Path.Combine(dir,Base.Path),pixel.Bytes);
        File.WriteAllText(Path.Combine(dir,"manifest.json"),JsonSerializer.Serialize(assets));
        return new Catalog(dir);
    }

    [Fact]
    public void VariantLookupAndMissingFile()
    {
        var pack=Pack(Base,Base with {Id="female",Gender="Female"},
            Base with {Id="variant",Form="A",Shiny=true,Orientation=Orientation.Back},
            Base with {Id="missing",Species=2,Path="missing.png"});
        Assert.Equal("female",pack.GetSprite(1,gender:"Female").Asset.Id);
        Assert.Equal("base",pack.GetSprite(1,gender:"Male").Asset.Id);
        Assert.Equal("variant",pack.GetSprite(1,"A",true,Orientation.Back).Asset.Id);
        Assert.Same(pack.GetSprite(0),pack.GetSprite(1,"A",true));
        Assert.Same(pack.GetSprite(0),pack.GetSprite(2));
    }

    [Fact]
    public void RejectIncompleteOrAmbiguousPack()
    {
        foreach(var invalid in new[]{Base with {License=""},Base with {Version=""},
            Base with {Path="../sprite.png"},Base with {Source="",Creator=null},
            Base with {Sha256=new string('0',64)}})
            Assert.Throws<InvalidDataException>(()=>Pack(invalid));
        Assert.Throws<InvalidDataException>(()=>Pack(Base,Base with {Id="collision"}));
    }
}
