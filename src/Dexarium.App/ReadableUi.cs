using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Dexarium.App;

// Presentation-only primitives shared by the wizard, inspector and editors.
public static class ReadableUi
{
    public static readonly FontFamily BodyFont=new("Segoe UI, Helvetica Neue, Noto Sans, DejaVu Sans, sans-serif");
    public static TextBlock Text(string text,UiTheme theme,double size=16,bool bold=false,string? color=null)=>new(){
        Text=text,FontFamily=BodyFont,FontSize=size,LineHeight=size*1.45,FontWeight=bold?FontWeight.SemiBold:FontWeight.Normal,
        Foreground=Brush.Parse(color??theme.Text),TextWrapping=TextWrapping.Wrap,MaxWidth=660};
    public static StackPanel Stack(params Control[] controls){var stack=new StackPanel{Spacing=12};foreach(var c in controls)stack.Children.Add(c);return stack;}
    public static Border Card(UiTheme theme,string title,params Control[] controls)
    {
        var content=Stack(Text(title,theme,18,true));foreach(var c in controls)content.Children.Add(c);
        return new(){Child=content,Padding=new Thickness(16),Margin=new Thickness(0,4),CornerRadius=new CornerRadius(5),
            Background=Brush.Parse(theme.Surface),BorderBrush=Brush.Parse(theme.Line),BorderThickness=new Thickness(1)};
    }
    public static Border Status(UiTheme theme,UiTone tone,string label,string? explanation=null)
    {
        var color=theme.Color(tone);
        var text=Text(color.Symbol+"  "+label,theme,16,true,color.Foreground);
        var content=Stack(text);
        if(!string.IsNullOrWhiteSpace(explanation))content.Children.Add(Text(explanation,theme,16,false,color.Foreground));
        var border=new Border{Child=content,Padding=new Thickness(12),CornerRadius=new CornerRadius(4),
            Background=Brush.Parse(color.Background),BorderBrush=Brush.Parse(color.Foreground),BorderThickness=new Thickness(3,0,0,0)};
        AutomationProperties.SetName(border,label+(explanation==null?"":". "+explanation));
        return border;
    }
    public static Control Value(UiTheme theme,string label,string value)=>Stack(Text(label,theme,14,true,theme.Secondary),Text(value,theme,16,value.Length<=80 && !value.Contains('\n')));
    public static Control Comparison(UiTheme theme,string title,string original,string destination,string reason,string? preservation=null,
        string beforeLabel="Original",string afterLabel="Destination")
    {
        var card=Card(theme,title,Value(theme,beforeLabel,original),Value(theme,afterLabel,destination));
        var content=(StackPanel)card.Child!;
        if(!string.IsNullOrWhiteSpace(reason))content.Children.Add(Text(reason,theme));
        if(preservation!=null)content.Children.Add(Status(theme,UiTone.Information,preservation));
        return card;
    }
    public static Control Bullets(UiTheme theme,IEnumerable<string> lines)
    {
        var stack=new StackPanel{Spacing=8};
        foreach(var line in lines)stack.Children.Add(Text("•  "+line,theme));
        return stack;
    }
    public static Expander Fold(UiTheme theme,string title,Func<Control> build)
    {
        var fold=new Expander{Header=Text(title,theme,17,true),HorizontalAlignment=HorizontalAlignment.Stretch,
            HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,6)};
        AutomationProperties.SetName(fold,title);
        fold.PropertyChanged+=(_,e)=>{if(e.Property==Expander.IsExpandedProperty && fold.IsExpanded && fold.Content==null)fold.Content=build();};
        return fold;
    }
}
