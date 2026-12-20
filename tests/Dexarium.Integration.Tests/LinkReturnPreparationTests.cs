using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.SaveAdapters;
using PKHeX.Core;

public class LinkReturnPreparationTests
{
    [Theory]
    [InlineData("no working copy")] [InlineData("no provenance")] [InlineData("cartridge")]
    [InlineData("ambiguous title")] [InlineData("damaged original")] [InlineData("damaged working copy")]
    public void UnsafePreparationLeavesArchiveAndOriginalUntouched(string scenario)
    {
        var folder=Directory.CreateTempSubdirectory();
        try{
            var raw=GenerationSixTests.Make(GameVersion.X);var engine=new PkhexEngine();var library=new Library(Fixture.Store,new GameBoy(engine,Registry.Default),engine);
            var path=Path.Combine(folder.FullName,"prepare.dexarium");library.Open(path,true);
            library.ImportReceived("main",raw,new("0004000000055D00","Dexarium Link 3DS","Installed","127.0.0.1","",DateTimeOffset.UtcNow,Digest.Hash(raw),Digest.Hash(raw),false));
            var save=library.Current!.Saves.Single();
            if(scenario!="no working copy"){
                var box=library.CreateBox("Prepare test");var capture=library.WorkingSource(save.Info.Id).First(c=>c.Source!.Box>0).Capture!.Value;
                library.MoveFromSave([capture],box);save=library.Current!.Saves.Single();
            }
            var receipts=save.Info.LinkHistory!;
            if(scenario=="no provenance")save=save with {Info=save.Info with {LinkHistory=null}};
            if(scenario=="cartridge")save=save with {Info=save.Info with {LinkHistory=[receipts[0] with {BackupName="CTR card"}]}};
            if(scenario=="ambiguous title")save=save with {Info=save.Info with {LinkHistory=[receipts[0],receipts[0] with {TitleId="0004000000055E00"}]}};
            if(scenario=="damaged original")save.Bytes[0]^=1;
            if(scenario=="damaged working copy")save=save with {WorkingBytes=new byte[1]};
            library.Current!.Saves[0]=save;
            var stored=File.ReadAllBytes(path);var original=(byte[])save.Bytes.Clone();
            Assert.ThrowsAny<Exception>(()=>library.PrepareLinkReturn(save.Info.Id));
            Assert.Equal(stored,File.ReadAllBytes(path));Assert.Equal(original,save.Bytes);
        }finally{folder.Delete(true);}
    }
}
