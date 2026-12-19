using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Dexarium.Presentation;

namespace Dexarium.App;

public sealed partial class Shell : Window
{
    readonly Workspace vm;
    readonly string pack;
    readonly Dictionary<string,Bitmap> images = [];
    bool light;
    bool compact;
    TextBox? search;
    const string ThemeKey="theme.txt";
    readonly string themeFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".dexarium",ThemeKey);
    void ApplyTheme()
    {
        RequestedThemeVariant=light?Avalonia.Styling.ThemeVariant.Light:Avalonia.Styling.ThemeVariant.Dark;
        Background=Ink(P.Ground);
    }
    void ChangeTheme(bool useLight)
    {
        light=useLight;
        ApplyTheme();
        Directory.CreateDirectory(Path.GetDirectoryName(themeFile)!);
        File.WriteAllText(themeFile,light?"light":"dark");
    }
    void Go(string page) => vm.Run(()=>vm.Navigate(page));
    static readonly string[] Pages=["Dashboard","Saves","Pokédex","Settings","Bank","Devices"];
    public Shell(Workspace workspace, string packStatus)
    {
        vm = workspace;
        recentArchives=new(Path.GetDirectoryName(themeFile)!);
        saveViewPreference=new(Path.GetDirectoryName(themeFile)!);
        defaultSaveView=saveView=saveViewPreference.Load();
        DataContext = vm;
        pack = packStatus;
        Title = "Dexarium";
        Width=1200; Height=800; MinWidth=800; MinHeight=560;
        try { light=File.Exists(themeFile) && File.ReadAllText(themeFile)=="light"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { light=false; }
        ApplyTheme();
        SizeChanged+=(_,e)=>{
            bool small=e.NewSize.Width<1020;
            if(compact!=small){compact=small;Draw();}
        };
        vm.PropertyChanged += (_,_) =>
        {
            if (vm.Page!="Saves" || vm.Pending!=null || vm.Status.Length>0) saveQuery="";
            Draw();
        };
        DragDrop.SetAllowDrop(this,true);
        AddHandler(DragDrop.DragOverEvent, (_,e) => e.DragEffects = DragDropEffects.Copy);
        AddHandler(DragDrop.DropEvent, (_,e) =>
        {
            var files = e.DataTransfer.TryGetFiles()?.ToArray();
            if (files is not {Length:1} || files[0].TryGetLocalPath() is not string path)
                vm.Run(()=>{},"Drop one local file at a time.");
            else if(path.EndsWith(".dexarium",StringComparison.OrdinalIgnoreCase))
                vm.Run(()=>vm.Open(path,false),"Verified and loaded.");
            else BankAction(()=>ImportSaveFile(path));
        });
        KeyDown += (_,e) =>
        {
            if ((e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) == 0) return;
            if(e.Key>=Key.D1 && e.Key<=Key.D6){e.Handled=true;Go(Pages[e.Key-Key.D1]);return;}
            if(e.Key==Key.F && search!=null){e.Handled=true;search.Focus();search.SelectAll();return;}
            string? action = e.Key switch { Key.N=>"New",Key.O=>"Open",Key.I=>"Import",Key.E=>"Export",_=>null };
            if (action == null) return;
            e.Handled = true;
            Pick(action);
        };
        Closed += async (_,_)=>{if(link!=null)await link.DisposeAsync();};
        Closed += (_,_) => { foreach (var b in images.Values) b.Dispose(); };
        Draw();
    }

    async void Pick(string action,string? game=null)
    {
        try
        {
            if (action == "Export" && vm.Selected == null) throw new IOException("Select a save to export.");
            if (action == "Import" && vm.PathName == null) throw new IOException("Open an archive first.");
            if (action is "Open" or "Import")
            {
                var files = await StorageProvider.OpenFilePickerAsync(new()
                {
                    Title = action == "Open" ? "Open .dexarium archive" : game==null?"Import Game Boy, GBA, DS or Checkpoint main save":$"Import Pokémon {game} save",
                    FileTypeFilter=action=="Open"?[new FilePickerFileType("Dexarium archives"){Patterns=["*.dexarium"]}]:null,
                    AllowMultiple = false
                });
                if (files.FirstOrDefault()?.TryGetLocalPath() is string path)
                {
                    if(action=="Open")vm.Run(()=>vm.Open(path,false),"Verified and loaded.");
                    else await ImportSaveFile(path,game);
                }
            }
            else
            {
                var file = await StorageProvider.SaveFilePickerAsync(new()
                {
                    Title = action == "New" ? "Create archive at a new path" : "Export to a new file",
                    SuggestedFileName = action == "New" ? "Collection.dexarium" :
                        vm.Selected!.Info.Format.StartsWith("3ds")?"main":(action=="Working"?"Working-":"")+vm.Selected.Info.Filename,
                    DefaultExtension = action == "New" ? "dexarium" : null
                });
                if (file?.TryGetLocalPath() is string path)
                    vm.Run(()=> { if (action=="New") vm.Open(path,true); else if(action=="Working")vm.ExportWorking(path); else vm.Export(path); },"Saved to " + path);
            }
        }
        catch (Exception e) { vm.Run(()=>{},e.Message); }
    }

    Image SpriteImage(int id, string label, string? form = null, bool shiny = false,int size=48,string? gender=null)
    {
        var sprite = vm.Sprite(id,form,shiny,gender);
        if (!images.TryGetValue(sprite.Asset.Sha256,out var bitmap))
        {
            try { bitmap = new Bitmap(new MemoryStream(sprite.Bytes)); }
            catch when (id != 0) { return SpriteImage(0,label,size:size); }
            images.Add(sprite.Asset.Sha256,bitmap);
        }
        int scale = sprite.Scale(size);
        var image = new Image { Source=bitmap, Width=Math.Min(size,sprite.Width*scale), Height=Math.Min(size,sprite.Height*scale), Stretch=Stretch.Uniform };
        RenderOptions.SetEdgeMode(image,EdgeMode.Aliased);
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
        AutomationProperties.SetName(image,label);
        return image;
    }

    internal void VerifyRendering()
    {
        var icon = SpriteImage(0,"Placeholder");
        if (icon.Width != 48 || icon.Height != 48 || RenderOptions.GetBitmapInterpolationMode(icon) != BitmapInterpolationMode.None)
            throw new InvalidOperationException("Pixel scaling failed.");
        using var target = new RenderTargetBitmap(new PixelSize(48,48));
        icon.Measure(new Size(48,48));
        icon.Arrange(new Rect(0,0,48,48));
        target.Render(icon);
        var buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(48*48*4);
        try
        {
            target.CopyPixels(new PixelRect(0,0,48,48),buffer,48*48*4,48*4);
            int Pixel(int x,int y) => System.Runtime.InteropServices.Marshal.ReadInt32(buffer,4*(y*48+x));
            if (Pixel(0,0)!=0 || Pixel(24,24)==0) throw new InvalidOperationException("Missing transparency or image.");
            for (int y=0;y<48;y++)
                for (int x=0;x<48;x++)
                    if (Pixel(x,y)!=Pixel(x-x%3,y-y%3))
                        throw new InvalidOperationException("Unexpected interpolation.");
        }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer); }
        if (vm.Bank.Enabled)
        {
            vm.Run(()=>vm.Navigate("Bank"));
            UpdateLayout();
            if(vm.Page!="Bank") throw new InvalidOperationException(vm.Status);
            Console.WriteLine($"Bank · {vm.Bank.Entries().Length} stored");
        }
        foreach (var page in new[]{"Saves","Pokédex","Settings","Dashboard"})
        {
            vm.Run(()=>vm.Navigate(page));
            if(page!="Pokédex" || vm.PathName==null)continue;
            UpdateLayout();
            var list=this.GetVisualDescendants().OfType<ListBox>().Single();
            foreach(int index in new[]{list.ItemCount-1,0})
            {
                list.ScrollIntoView(index);
                UpdateLayout();
                if(list.ContainerFromIndex(index)==null)
                    throw new InvalidOperationException("Pokédex scroll target was not rendered.");
            }
        }
    }

}
