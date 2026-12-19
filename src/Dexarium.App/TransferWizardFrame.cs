using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dexarium.Presentation;

namespace Dexarium.App;

// Shared modal chrome; the shell supplies the existing typography and buttons.
public sealed class TransferWizardFrame : UserControl
{
    readonly TransferWizard wizard;
    readonly Func<TransferStep,Control> render;
    readonly TextBlock heading,progress,error;
    readonly ContentControl body=new();
    readonly ScrollViewer scroll;
    readonly Button back,next,transfer;
    readonly CheckBox consent;
    readonly UiTheme theme;
    readonly ContentControl status=new(){Name="WizardStatus"};
    bool updating;

    public TransferWizardFrame(TransferWizard wizard,Func<TransferStep,Control> render,
        Func<string,Action,Button> button,Func<string,TextBlock> text,Action finished,Action cancelled,UiTheme? theme=null)
    {
        this.wizard=wizard;this.render=render;
        this.theme=theme??UiTheme.Dark;
        heading=text("");heading.Focusable=true;heading.Name="WizardHeading";
        heading.FontSize+=6;heading.FontWeight=FontWeight.SemiBold;
        heading.LineHeight=heading.FontSize*1.3;
        progress=text("");progress.Name="WizardProgress";
        error=text("");error.Name="WizardError";
        consent=new CheckBox {Name="TransferConsent",Content=text(TransferWizardText.Consent),HorizontalContentAlignment=HorizontalAlignment.Stretch};
        AutomationProperties.SetName(consent,TransferWizardText.Consent);
        consent.IsCheckedChanged+=(_,_)=>{if(!updating){wizard.SetConsent(consent.IsChecked==true);UpdateActions();}};
        back=button("Back",()=>{wizard.Back();Refresh();});back.Name="WizardBack";
        next=button("Next",()=>{wizard.Next();Refresh();});next.Name="WizardNext";
        transfer=button("Transfer",()=>{if(wizard.Transfer())finished();else Refresh();});transfer.Name="WizardTransfer";
        var cancel=button("Cancel",()=>{wizard.Cancel();cancelled();});cancel.Name="WizardCancel";
        var actions=new Grid {ColumnDefinitions=new("*,*,*")};
        Grid.SetColumn(back,1);Grid.SetColumn(next,2);Grid.SetColumn(transfer,2);
        foreach(var control in new[]{cancel,back,next,transfer}){control.Margin=new Thickness(4,0);actions.Children.Add(control);}
        var footer=new StackPanel {Spacing=10,Children={error,consent,actions},Margin=new Thickness(0,12,0,0)};
        var header=new StackPanel {Spacing=8,Children={progress,heading},Margin=new Thickness(0,0,0,16)};
        scroll=new ScrollViewer {Name="WizardScroll",Content=new StackPanel{Spacing=16,Children={status,body}},HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(0,0,10,0)};
        var layout=new Grid {RowDefinitions=new("Auto,*,Auto")};
        Grid.SetRow(scroll,1);Grid.SetRow(footer,2);layout.Children.Add(header);layout.Children.Add(scroll);layout.Children.Add(footer);
        Content=layout;
        KeyboardNavigation.SetTabNavigation(this,KeyboardNavigationMode.Cycle);
        Refresh();
    }
    public void Refresh(string? focusName=null)
    {
        updating=true;
        heading.Text=TransferWizardText.Title(wizard.Step);
        AutomationProperties.SetName(heading,heading.Text);
        progress.Text=$"Step {(int)wizard.Step+1} of 3 · "+(wizard.Step==TransferStep.Prepare?
            $"{wizard.Unresolved} choice{(wizard.Unresolved==1?"":"s")} remaining":"Destination → Prepare → Review");
        error.Text=wizard.Error;error.IsVisible=wizard.Error!=null;
        error.Foreground=Brush.Parse(theme.Error.Foreground);
        bool blocked=wizard.Step!=TransferStep.Destination && TransferDetails.HasBlocker(wizard.Preview);
        var tone=wizard.Step==TransferStep.Destination?UiTone.Information:blocked?UiTone.Error:wizard.Unresolved>0?UiTone.Attention:wizard.Ready?UiTone.Success:UiTone.Error;
        status.Content=ReadableUi.Status(theme,tone,blocked?"Transfer blocked · a required condition cannot be met":TransferDetails.Progress(wizard.Step,wizard.Ready,wizard.Unresolved));
        body.Content=render(wizard.Step);
        consent.IsVisible=wizard.Step==TransferStep.Review && wizard.Preview?.Universal==true;
        consent.IsChecked=wizard.Consent;
        updating=false;UpdateActions();
        if(focusName==null)scroll.Offset=default;
        // Detached control tests need no platform. A live modal focuses the
        // replacement selector after refresh, or its new page heading.
        if(this.GetVisualRoot()!=null)Dispatcher.UIThread.Post(()=>{
            var target=focusName==null?heading:this.GetLogicalDescendants().OfType<Control>().FirstOrDefault(c=>c.Name==focusName)??heading;
            target.Focus(NavigationMethod.Directional);
        },DispatcherPriority.Loaded);
    }
    void UpdateActions()
    {
        consent.IsEnabled=wizard.Ready && !wizard.Cancelled && !wizard.Completed;
        back.IsVisible=wizard.Step!=TransferStep.Destination;back.IsEnabled=!wizard.Cancelled && !wizard.Completed;
        next.IsVisible=wizard.Step!=TransferStep.Review;next.IsEnabled=wizard.CanNext;
        transfer.IsVisible=wizard.Step==TransferStep.Review;transfer.IsEnabled=wizard.CanTransfer;
    }
}
