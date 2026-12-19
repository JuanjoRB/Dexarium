using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Automation;
using Avalonia.Styling;

namespace Dexarium.App;

internal record Palette(string Ground,string Rail,string Surface,string Line,string Text,string Soft,
    string Accent,string Good,string Selection,string Primary,string OnPrimary,string Focus)
{
    public string Warning=>Ground==UiTheme.Light.Ground?UiTheme.Light.Attention.Foreground:UiTheme.Dark.Attention.Foreground;
    public string Info=>Ground==UiTheme.Light.Ground?UiTheme.Light.Information.Foreground:UiTheme.Dark.Information.Foreground;
    public string Error=>Ground==UiTheme.Light.Ground?UiTheme.Light.Error.Foreground:UiTheme.Dark.Error.Foreground;
    public static Palette Night = new("#171A1C","#1D2123","#23282A","#667579","#F1EDDF","#B2BBB7",
        "#F38B70","#9DD6AE","#1E3041","#ADC6D9","#12212D","#A1C9EA");
    public static Palette Day = new("#F6F3EA","#E9E6DC","#FFFDF5","#7D878B","#222826","#525D59",
        "#9D3929","#23613E","#EAF3FA","#293F4D","#FFFFFF","#1F577A");
}

public sealed partial class Shell
{
    Palette P => light ? Palette.Day : Palette.Night;
    UiTheme VisualTheme=>light?UiTheme.Light:UiTheme.Dark;
    const int Pad=24, Gap=16, Small=8, Tiny=4, IconSize=20;
    internal static readonly FontFamily Pixel = new("avares://Dexarium.App/Fonts#Jersey 10");
    static readonly FontFamily Mono = new("Menlo, Consolas, monospace");
    static IBrush Ink(string value) => Brush.Parse(value);
    TextBlock Txt(string text,double size=14,string? color=null,bool bold=false,FontFamily? font=null)
        => new() { Text=text, FontSize=font==null?Math.Max(14,size+2):size, LineHeight=(font==null?Math.Max(14,size+2):size)*1.45,
            Foreground=Ink(color??P.Text), FontFamily=font??ReadableUi.BodyFont,
            FontWeight=bold?FontWeight.SemiBold:FontWeight.Normal,TextWrapping=TextWrapping.Wrap,
            VerticalAlignment=VerticalAlignment.Center };
    TextBlock Caption(string text,string? color=null)=>Txt(text,13,color??P.Soft);
    TextBlock Code(string text,string? color=null) => Txt(text,13,color??P.Soft,false,Mono);
    TextBlock DisplayText(string text,double size=32,string? color=null)=>Txt(text,size,color,false,Pixel);
    TextBlock Stamp(string text,string? color=null) => DisplayText(text,19,color??P.Soft);
    static StackPanel Stack(double gap,params Control[] items)
    {
        var p=new StackPanel {Spacing=gap};
        foreach(var item in items) p.Children.Add(item);
        return p;
    }
    static StackPanel Row(double gap,params Control[] items)
    {
        var row=Stack(gap,items);
        row.Orientation=Orientation.Horizontal;
        row.VerticalAlignment=VerticalAlignment.Center;
        return row;
    }
    static Grid Columns(string widths,params Control[] items)
    {
        var g=new Grid {ColumnDefinitions=new ColumnDefinitions(widths)};
        for(int i=0;i<items.Length;i++){Grid.SetColumn(items[i],i);g.Children.Add(items[i]);}
        return g;
    }
    static DockPanel Above(Control top,Control rest)
    {
        DockPanel.SetDock(top,Dock.Top);
        return new DockPanel { Children={top,rest} };
    }
    Border Box(Control child,int padding=0,string? fill=null,bool border=false) => new()
    {
        Child=child, Background=Ink(fill??"Transparent"),Padding=new Thickness(padding),
        BorderBrush=Ink(P.Line),BorderThickness=new Thickness(border?1:0),CornerRadius=new CornerRadius(3)
    };
    Border Rule() => new(){Height=1,Background=Ink(P.Line)};
    static ScrollViewer Scroll(Control c) => new(){Content=c,Padding=new Thickness(0,0,12,0),HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
    Button Press(Control content,string label,Action click,bool selected=false,bool primary=false,bool framed=false)
    {
        var b=new Button
        {
            Content=content, Background=Ink(primary?P.Primary:selected?P.Selection:framed?P.Surface:"Transparent"),
            Foreground=Ink(primary?P.OnPrimary:P.Text),CornerRadius=new CornerRadius(3),
            BorderBrush=Ink(selected?P.Info:framed?P.Line:"Transparent"),
            BorderThickness=selected?new Thickness(3,0,0,0):new Thickness(1),
            MinHeight=40, Padding=new Thickness(12,Small), HorizontalAlignment=HorizontalAlignment.Stretch,
            HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Center
        };
        AutomationProperties.SetName(b,label);
        b.Click+=(_,_)=>click();
        b.GotFocus+=(_,_)=>{b.BorderBrush=Ink(P.Focus);b.BorderThickness=new Thickness(2);};
        b.LostFocus+=(_,_)=>{b.BorderBrush=Ink(selected?P.Info:framed?P.Line:"Transparent");b.BorderThickness=selected?new Thickness(3,0,0,0):new Thickness(1);};
        return b;
    }
    Button Command(string label,Action click,string? glyph=null,bool primary=false,bool selected=false)
    {
        bool destructive=label.StartsWith("Delete",StringComparison.Ordinal) || label.StartsWith("Release",StringComparison.Ordinal);
        var color=destructive?P.Error:primary?P.OnPrimary:selected?P.Info:P.Text;
        var title=Txt(label,14,color,true);
        return Press(glyph==null?title:Row(Small,Mark(glyph,color),title),label,click,selected,primary&&!destructive,!primary||destructive);
    }
    Control Section(string name,string? caption=null) => Columns("*,Auto",Txt(name,17,P.Text,true),Caption(caption??""));
    Control Pair(string name,string value,string? color=null) =>
        Columns("*,Auto",Txt(name,14,P.Soft),Caption(value,color??P.Text));
    Control Mark(string id,string? color=null,int size=IconSize) => new PixelMark(id,Ink(color??P.Soft),size);
    Control State(string label) => Row(Small,Mark("check",P.Good),Txt(label,13,P.Good,true));
}

internal sealed class PixelMark : Control
{
    // Ten by ten glyphs, one grid shared by toolbar, navigation and status.
    static readonly Dictionary<string,string> Marks=new()
    {
        ["Dashboard"]="1111001111/1111001111/1111001111/1111001111/0/0/1111001111/1111001111/1111001111/1111001111",
        ["Saves"]="011111111/010100101/010100101/010111101/010000001/011111111/011000011/011011011/011000011/011111111",
        ["Pokédex"]="0011111100/0110000110/0101111010/0101001010/0101111010/0100000010/0111111110/0100100010/0101110010/0111111110",
        ["Bank"]="0111111110/1100000011/1011111101/1010000101/1011111101/1000000001/1111111111/1000110001/1000000001/1111111111",
        ["Devices"]="1111111111/1000000001/1011111101/1000000001/1111111111/1000000001/1101110101/1000000001/1111111111",
        ["Settings"]="000011/010111101/00111111/011100111/1110000111/1110000111/011100111/00111111/010111101/000011",
        ["folder"]="0/1111000000/1001111111/1000000001/1111111111/1000000001/1000000001/1000000001/1111111111",
        ["plus"]="0/000011/000011/000011/011111111/011111111/000011/000011/000011",
        ["check"]="0001111/011000011/010000001/010000101/010001001/010110001/010000001/00100001/0001001/000011",
        ["export"]="000011/0001111/00101101/010011001/000011/000011/1000000001/1000000001/1111111111",
        ["import"]="000011/000011/010011001/00101101/0001111/000011/1000000001/1000000001/1111111111",
        ["back"]="0/0001/0011/011/1111111111/1111111111/011/0011/0001",
        ["right"]="0/00011/000011/0000011/00000011/00000011/0000011/000011/00011",
        ["archive"]="1111111111/1000000001/1111111111/010000001/010111101/010000001/010000001/011111111",
        ["logo"]="011111111/1122222211/1220000221/1220110221/1220110221/1111111111/1333333331/1331111331/1333333331/011111111",
        ["star"]="000011/000011/0001111/1111111111/011111111/00111111/00111111/011100111/011000011"
    };
    readonly string id;
    readonly IBrush ink;
    public PixelMark(string name,IBrush brush,int size)
    {
        id=name;ink=brush;Width=Height=size;
        VerticalAlignment=VerticalAlignment.Center;
        RenderOptions.SetEdgeMode(this,EdgeMode.Aliased);
    }
    public override void Render(DrawingContext c)
    {
        var matrix=Marks[id].Split('/');
        IBrush[] palette=[Brushes.Transparent,ink,Brush.Parse("#DA6146"),Brush.Parse("#80ACA0")];
        var step=Width/10;
        for(int y=0;y<matrix.Length;y++)
            for(int x=0;x<matrix[y].Length;x++)
                if(matrix[y][x]!='0')c.FillRectangle(palette[matrix[y][x]-'0'],new Rect(x*step,y*step,step,step));
    }
}

// A quiet specimen field, with four stepped registration marks clear of the artwork.
internal sealed class SpecimenStage(Palette colors) : Control
{
    public override void Render(DrawingContext c)
    {
        int w=(int)Bounds.Width,h=(int)Bounds.Height;
        var grid=Brush.Parse(colors.Line);
        var pin=Brush.Parse(colors.Good);
        c.FillRectangle(Brush.Parse(colors.Ground),Bounds.WithX(0).WithY(0));
        for(int x=12;x<w;x+=12)
            for(int y=12;y<h;y+=12)c.FillRectangle(grid,new Rect(x,y,2,2));
        foreach(int x in new[]{8,w-10})
            foreach(int y in new[]{8,h-10})
            {
                c.FillRectangle(pin,new Rect(x>8?x-10:x,y,12,2));
                c.FillRectangle(pin,new Rect(x,y>8?y-10:y,2,12));
            }
        int cx=w/2;
        c.FillRectangle(grid,new Rect(cx-36,h-28,72,8));
        c.FillRectangle(grid,new Rect(cx-44,h-26,88,4));
    }
}
