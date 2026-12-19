using System.Numerics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;
using Dexarium.Domain;
using Dexarium.Presentation;

namespace Dexarium.App;

internal sealed class Emblem : Control
{
    // All save views share one small color/monochrome pair per title.
    static readonly Dictionary<string,(Bitmap Color,Bitmap Gray)?> artwork=new();
    readonly Bitmap? image;

    static (Bitmap Color,Bitmap Gray)? Load(string game)
    {
        var uri=new Uri($"avares://Dexarium.App/GameArt/{game.Replace(" ","")}.png");
        if(!AssetLoader.Exists(uri))return null;
        using var stream=AssetLoader.Open(uri);
        using var source=SKBitmap.Decode(stream);
        if(source==null)return null;
        const int edge=128;
        using var tile=new SKBitmap(edge,edge,SKColorType.Bgra8888,SKAlphaType.Premul);
        using var canvas=new SKCanvas(tile);
        using var paint=new SKPaint {FilterQuality=SKFilterQuality.High};
        float scale=(float)edge/Math.Max(source.Width,source.Height);
        float w=scale*source.Width,h=scale*source.Height;
        var destination=SKRect.Create((edge-w)/2,(edge-h)/2,w,h);
        Bitmap RenderTile()
        {
            canvas.Clear(SKColors.Transparent);
            canvas.DrawBitmap(source,destination,paint);
            canvas.Flush();
            return new Bitmap(PixelFormat.Bgra8888,AlphaFormat.Premul,tile.GetPixels(),
                new PixelSize(edge,edge),new Avalonia.Vector(96,96),tile.RowBytes);
        }
        var color=RenderTile();
        using var gray=SKColorFilter.CreateColorMatrix([
            .213f,.715f,.072f,0,0,
            .213f,.715f,.072f,0,0,
            .213f,.715f,.072f,0,0,
            0,0,0,1,0]);
        paint.ColorFilter=gray;
        return (color,RenderTile());
    }

    readonly string[] rows=[];
    readonly IBrush[] colors=[];
    public Emblem(string game,int size,bool owned=true)
    {
        Width=Height=size;
        HorizontalAlignment=HorizontalAlignment.Center;
        VerticalAlignment=VerticalAlignment.Center;
        if(!artwork.TryGetValue(game,out var pair))artwork[game]=pair=Load(game);
        if(pair is {} images)
        {
            image=owned?images.Color:images.Gray;
            RenderOptions.SetBitmapInterpolationMode(this,BitmapInterpolationMode.HighQuality);
            return;
        }
        var art=GameEmblem.All[game];
        rows=art.Pixels.Split('/');
        var ramp=owned?art.Ramp:"272C31 555F67 8B959A BBC3C6 F0F1EE";
        colors=("192127 "+ramp).Split(' ').Select(c=>(IBrush)Brush.Parse("#"+c)).ToArray();
        RenderOptions.SetEdgeMode(this,EdgeMode.Aliased);
    }

    public override void Render(DrawingContext context)
    {
        if(image!=null)
        {
            context.DrawImage(image,new Rect(Bounds.Size));
            return;
        }
        double step=Width/16;
        for(int pass=0;pass<2;pass++)
        for(int y=0;y<rows.Length;y++)
        for(int x=0;x<rows[y].Length;x++)
        {
            char pixel=rows[y][x];
            if(pixel=='.')continue;
            var rect=new Rect((x+1)*step,(y+1)*step,step,step);
            if(pass==0)
            {
                context.FillRectangle(colors[0],rect.Inflate(new Thickness(step,0)));
                context.FillRectangle(colors[0],rect.Inflate(new Thickness(0,step)));
            }
            else context.FillRectangle(colors[pixel-'0'],rect);
        }
    }
}

// A dotted trail joins the titles in release groups. It carries no trade eligibility information.
internal sealed class AtlasTrail(Palette palette,int count) : Control
{
    public override void Render(DrawingContext context)
    {
        var ink=Brush.Parse(palette.Line);
        double stride=Bounds.Width/count;
        for(int i=0;i<count-1;i++)
        {
            double x=Math.Round((i+.5)*stride),mid=Math.Round((i+1)*stride);
            int y=i%2==0?34:54;
            for(double d=0;d<stride/2;d+=8)
            {
                context.FillRectangle(ink,new Rect(mid-d-4,y,4,4));
                context.FillRectangle(ink,new Rect(mid+d,88-y,4,4));
            }
            context.FillRectangle(ink,new Rect(mid-1,34,2,24));
            context.FillRectangle(ink,new Rect(mid-3,43,6,6));
        }
    }
}

public sealed partial class Shell
{
    Control GameIcon(Metadata info,int size)
    {
        var candidates=SaveAtlas.Candidates(info);
        if(candidates.Length==1)return new Emblem(candidates[0],size);
        // Show both emblems for a shared layout until its owner chooses the game.
        var pair=new Grid {Width=size,Height=size};
        foreach(var title in candidates)
            pair.Children.Add(new Emblem(title,size*2/3) {
                HorizontalAlignment=title==candidates[0]?HorizontalAlignment.Left:HorizontalAlignment.Right,
                VerticalAlignment=title==candidates[0]?VerticalAlignment.Top:VerticalAlignment.Bottom });
        return pair;
    }

    Control AtlasView(Control toggle)
    {
        var atlas=new SaveAtlas(vm.Saves);
        var top=Stack(8,Columns("*,Auto",DisplayText("Save Atlas"),toggle),
            Columns("152,20,*",DexMeter("Titles collected",atlas.Collected,atlas.Games.Length,true,HelpTopic.Atlas),
                new Border(),Stack(5,Txt("Choose a gray emblem to import a save.",13,P.Soft),
                    Txt("A gold frame marks all badges in one save.",13,Gold))),Rule());
        var map=Stack(6);
        if(atlas.Unlabeled.Length>0)
        {
            var unlabeled=Stack(4);
            foreach(var s in atlas.Unlabeled)
                unlabeled.Children.Add(Press(Columns("46,*",GameIcon(s.Info,36),
                    Stack(2,Txt(s.Info.Display(),14,bold:true),Code($"{s.Info.Trainer} · {s.Info.Filename}"))),
                    $"Choose a game for {s.Info.Filename}",()=>vm.Run(()=>vm.Inspect(s))));
            map.Children.Add(new Expander {Header=$"Choose game labels · {atlas.Unlabeled.Length} saves",Content=unlabeled,
                HorizontalAlignment=HorizontalAlignment.Stretch});
        }
        var lanes=new List<List<Button>>();
        foreach(var group in atlas.Games.GroupBy(g=>g.Title.Generation).OrderBy(g=>g.Key))
        {
            var games=group.ToArray();
            string region=group.Key switch {1=>"I   Kanto",2=>"II   Johto",3=>"III   Hoenn + Kanto",4=>"IV   Sinnoh + Johto",5=>"V   Unova",6=>"VI   Kalos + Hoenn",7=>"VII   Alola",_=>group.Key.ToString()};
            var heading=Stamp("Gen "+region,P.Accent);
            var total=Caption($"{games.Count(g=>g.Owned)} / {games.Length}");
            Control label=compact?Columns("*,Auto",heading,total):Stack(6,heading,total);
            label.VerticalAlignment=VerticalAlignment.Center;
            var lane=new List<Button>();
            lanes.Add(lane);
            var track=new Grid();
            track.Children.Add(new AtlasTrail(P,games.Length){IsHitTestVisible=false});
            var nodes=new Grid {ColumnDefinitions=new ColumnDefinitions(string.Join(",",games.Select(_=>"*")))};
            track.Children.Add(nodes);
            for(int i=0;i<games.Length;i++)
            {
                var node=AtlasNode(games[i]);
                node.Margin=new Thickness(0,i%2*20,0,20-i%2*20);
                Grid.SetColumn(node,i);
                nodes.Children.Add(node);
                lane.Add(node);
                node.KeyDown+=(_,e)=>{
                    int row=lanes.IndexOf(lane),col=lane.IndexOf(node);
                    var (r,c)=e.Key switch {
                        Key.Left=>(row,col-1), Key.Right=>(row,col+1),
                        Key.Up=>(row-1,col), Key.Down=>(row+1,col), _=>(-1,-1)
                    };
                    if(r<0 || r>=lanes.Count || c<0 || r==row && c>=lane.Count)return;
                    if(r!=row)c=(int)((col+.5)*lanes[r].Count/lane.Count);
                    var next=lanes[r][c];
                    next.Focus(NavigationMethod.Directional);
                    next.BringIntoView();
                    e.Handled=true;
                };
            }
            if(lanes.Count>1)map.Children.Add(Rule());
            map.Children.Add(compact?Stack(4,label,track):Columns("170,*",label,track));
        }
        return Above(top,Scroll(Box(map,12)));
    }

    Button AtlasNode(AtlasGame game)
    {
        var name=game.Title.Game;
        var saves=game.Saves;
        bool selected=saves.Any(s=>s.Info.Id==vm.Selected?.Info.Id);
        var sample=selected?vm.Selected:saves.FirstOrDefault();
        var stats=sample==null?null:vm.Details(sample);
        bool gold=saves.Select(vm.Details).Any(a=>!Alola(a) && BitOperations.PopCount((uint)a.Badges)==BadgeCount(a));
        string count=saves.Length==1?"1 save":$"{saves.Length} saves";
        var detail=stats==null?"Import a save":$"{stats.Trainer} · {stats.PlayTime}\n"+
            (Alola(stats)?"Alola ":$"{BitOperations.PopCount((uint)stats.Badges)}/{BadgeCount(stats)} badges · ")+$"Pokédex {stats.Dex.Count(x=>x.Owned)}/{stats.Dex.Length}";
        var icon=Box(new Emblem(name,48,game.Owned),6,gold?GoldFill:game.Owned?P.Surface:P.Rail,true);
        icon.Width=icon.Height=64;
        icon.BorderThickness=new Thickness(2);
        var stage=new Grid {Width=78,Height=70,HorizontalAlignment=HorizontalAlignment.Center,Children={icon}};
        if(gold)
        {
            var award=Box(Mark("star",Gold,14),3,GoldFill);
            award.HorizontalAlignment=HorizontalAlignment.Left;
            award.VerticalAlignment=VerticalAlignment.Top;
            stage.Children.Add(award);
        }
        if(saves.Length>1)
        {
            var badge=Box(Txt(saves.Length.ToString(),12,P.OnPrimary,true),3,P.Primary);
            badge.HorizontalAlignment=HorizontalAlignment.Right;
            badge.VerticalAlignment=VerticalAlignment.Top;
            stage.Children.Add(badge);
        }
        var title=DisplayText(name,19,game.Owned?P.Text:P.Soft);
        title.TextAlignment=TextAlignment.Center;
        var node=Press(Stack(2,stage,title),$"{name}, {count}. {detail}",()=>{
            if(saves.Length==1)vm.Run(()=>vm.Inspect(saves[0]));
            else OpenAtlasGame(game);
        });
        AutomationProperties.SetHelpText(node,(selected?"Selected. ":"")+(gold?"All badges earned. ":"")+
            (saves.Length>1?"Choose a save to analyze.":game.Owned?"Open Analyzer.":"Import a save."));
        node.Padding=new Thickness(1);
        node.HorizontalAlignment=HorizontalAlignment.Center;
        node.MinWidth=88;
        void Highlight()
        {
            bool active=node.IsPointerOver || node.IsKeyboardFocusWithin;
            icon.BorderBrush=Ink(active?P.Focus:selected?P.Accent:gold?Gold:game.Owned?P.Good:P.Line);
            icon.Background=Ink(active||selected?P.Selection:gold?GoldFill:game.Owned?P.Surface:P.Rail);
            title.Foreground=Ink(active||selected?P.Accent:game.Owned?P.Text:P.Soft);
            title.Text=selected?"▸ "+name:name;
        }
        Highlight();
        node.PointerEntered+=(_,_)=>Highlight();
        node.PointerExited+=(_,_)=>Highlight();
        var tip=Box(Stack(4,Txt($"{name} · {count}",14,bold:true),Txt(detail,13,P.Soft)),10,P.Surface,true);
        ToolTip.SetTip(node,tip);
        ToolTip.SetShowDelay(node,250);
        node.GotFocus+=(_,e)=>{Highlight();if(e.NavigationMethod!=NavigationMethod.Pointer)ToolTip.SetIsOpen(node,true);};
        node.LostFocus+=(_,_)=>{Highlight();ToolTip.SetIsOpen(node,false);};
        node.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)ToolTip.SetIsOpen(node,false);};
        return node;
    }

    async void OpenAtlasGame(AtlasGame game)
    {
        try { await ChooseAtlasSave(game); }
        catch(Exception ex) { vm.Run(()=>{}, "Could not open the game · "+ex.Message); }
    }

    async Task ChooseAtlasSave(AtlasGame game)
    {
        var title=game.Title.Game;
        if(!game.Owned)
        {
            var family=SaveTitles.Family(game.Title.Format);
            if(await Ask($"Import Pokémon {title}?",Stack(10,new Emblem(title,64),
                Txt(family==title?"Choose a save file for this game.":$"{family} share a save layout. Choose a file you know is from {title} to label it {title}.")),
                "Choose file",310))Pick("Import",title);
            return;
        }
        var choice=Options("Choose a save",game.Saves.Select((s,i)=>$"{s.Info.Trainer} · {SaveLabel(s,i)}").ToArray());
        if(!await Ask("Pokémon "+title,Stack(12,new Emblem(title,64),choice),"Open save",310) || choice.SelectedIndex<0)return;
        vm.Run(()=>vm.Inspect(game.Saves[choice.SelectedIndex]));
    }
}
