using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Dexarium.Completion;
using Dexarium.Presentation;

namespace Dexarium.App;

public sealed partial class Shell
{
    Button Info(HelpTopic topic)
    {
        var (title,text)=Glossary.Get(topic);
        var blue=light?"#405C73":"#C2D8E9";
        var edge=light?"#71899D":"#8BA9BE";
        var glyph=Txt("i",11,blue,true);
        glyph.HorizontalAlignment=HorizontalAlignment.Center;
        var bubble=new Border {
            Child=glyph,Width=16,Height=16,CornerRadius=new CornerRadius(8),
            Background=Ink(light?"#DCE8F0":"#334859"),
            BorderBrush=Ink(edge),BorderThickness=new Thickness(1)
        };
        var icon=new Button {
            Content=bubble,Width=24,Height=24,MinWidth=24,MinHeight=24,Padding=new Thickness(0),
            CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(2),
            BorderBrush=Ink("Transparent"),Background=Ink("Transparent"),Foreground=Ink(blue),
            HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center,Focusable=true
        };
        AutomationProperties.SetName(icon,"About "+title);
        AutomationProperties.SetHelpText(icon,text);
        var tip=new ToolTip {
            Content=Stack(3,Txt(title,13,blue,true),Txt(text,13)),MaxWidth=272,
            Padding=new Thickness(9,7),Background=Ink(light?"#E7EFF5":"#253440"),Foreground=Ink(P.Text),
            BorderBrush=Ink(edge),BorderThickness=new Thickness(1)
        };
        ToolTip.SetTip(icon,tip);
        ToolTip.SetPlacement(icon,PlacementMode.Bottom);
        ToolTip.SetShowDelay(icon,300);
        icon.GotFocus+=(_,e)=>{
            icon.BorderBrush=Ink(P.Focus);
            if(e.NavigationMethod!=NavigationMethod.Pointer)ToolTip.SetIsOpen(icon,true);
        };
        icon.Click+=(_,e)=>{ ToolTip.SetIsOpen(icon,true);e.Handled=true; };
        icon.LostFocus+=(_,_)=>{
            icon.BorderBrush=Ink("Transparent");
            ToolTip.SetIsOpen(icon,false);
        };
        icon.KeyDown+=(_,e)=>{
            if(e.Key!=Key.Escape || !ToolTip.GetIsOpen(icon))return;
            ToolTip.SetIsOpen(icon,false);
            e.Handled=true;
        };
        return icon;
    }

    Control Explain(Control label,HelpTopic topic)
    {
        var group=Columns("*,4,24",label,new Border(),Info(topic));
        group.HorizontalAlignment=HorizontalAlignment.Left;
        return group;
    }

    static HelpTopic AwardHelp(DexState state)=>state switch {
        DexState.Complete=>HelpTopic.LivingDex,DexState.Collected=>HelpTopic.Collected,
        DexState.Registered=>HelpTopic.Registered,_=>HelpTopic.Unregistered
    };
}
