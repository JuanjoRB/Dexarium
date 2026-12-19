using Dexarium.Application;
using Dexarium.Completion;
using Dexarium.Presentation;
using Dexarium.SpriteCatalog;

public class DevicesNavigationTests
{
    [Fact]
    public void DevicesRequiresLoadedArchiveAndDisappearsOnClose()
    {
        string folder=Directory.CreateTempSubdirectory().FullName;
        try{
            var library=new Library(Fixture.Store,Fixture.Adapter);
            var workspace=new Workspace(library,new Kanto(),new Catalog());
            Assert.False(workspace.DevicesAvailable);
            workspace.Navigate("Settings");
            workspace.Navigate("Devices");
            Assert.Equal("Settings",workspace.Page);
            workspace.Open(Path.Combine(folder,"test.dexarium"),true);
            Assert.True(workspace.DevicesAvailable);
            workspace.Navigate("Devices");
            Assert.Equal("Devices",workspace.Page);
            workspace.Close();
            Assert.False(workspace.DevicesAvailable);
            Assert.Equal("Dashboard",workspace.Page);
            workspace.Navigate("Devices");
            Assert.Equal("Dashboard",workspace.Page);
        }finally{Directory.Delete(folder,true);}
    }
}
