using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Dexarium.App;
using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Presentation;

// No native window, screenshots, test-only platform or network dependency.
// These tests exercise the real control tree and button/check-box handlers;
// font measurement and visual acceptance remain manual.
[Collection("Readable controls")]
public class TransferWizardViewTests
{
    static TextBlock Text(string value)=>new(){Text=value,TextWrapping=TextWrapping.Wrap,MaxWidth=500};
    static Button Button(string value,Action action){var button=new Button{Content=Text(value)};button.Click+=(_,_)=>action();return button;}
    static TransferPreview Plan()=>new(Guid.Empty,Guid.Empty,1,new(1,0,20,1),false,null,"","revision","digest"){
        Universal=true,Plan=new([],[],[],null)};
    static T Find<T>(TransferWizardFrame view,string name) where T:Control=>view.GetLogicalDescendants().OfType<T>().Single(c=>c.Name==name);
    static void Click(TransferWizardFrame view,string name)=>Find<Button>(view,name).RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));

    [Fact]
    public void RealControlTreeNavigatesThreeStepsAndRequiresUncheckedConsent()
    {
        int writes=0,finished=0,cancelled=0;
        var wizard=new TransferWizard(Plan,(_,_)=>writes++);wizard.Refresh();
        var view=new TransferWizardFrame(wizard,s=>Text("Content for "+s),Button,Text,()=>finished++,()=>cancelled++);
        Assert.Contains("Step 1 of 3",Find<TextBlock>(view,"WizardProgress").Text);
        Assert.False(Find<Button>(view,"WizardBack").IsVisible);
        Click(view,"WizardNext");Assert.Contains("Step 2 of 3",Find<TextBlock>(view,"WizardProgress").Text);
        Click(view,"WizardNext");Assert.Contains("Step 3 of 3",Find<TextBlock>(view,"WizardProgress").Text);
        var consent=Find<CheckBox>(view,"TransferConsent");Assert.True(consent.IsVisible);Assert.NotEqual(true,consent.IsChecked);
        Assert.False(Find<Button>(view,"WizardTransfer").IsEnabled);
        consent.IsChecked=true;Assert.True(Find<Button>(view,"WizardTransfer").IsEnabled);
        Click(view,"WizardBack");Assert.False(wizard.Consent);Click(view,"WizardNext");Assert.NotEqual(true,consent.IsChecked);
        consent.IsChecked=true;Click(view,"WizardTransfer");Assert.Equal(1,writes);Assert.Equal(1,finished);Assert.Equal(0,cancelled);
        Click(view,"WizardTransfer");Assert.Equal(1,writes);
    }

    [Fact]
    public void MultipleConflictsDisableNextAndCancelDoesNotWrite()
    {
        var moves=new[]{1,2}.Select(i=>new UniversalMoveReview(i,473,"Move "+i,10,0,UniversalMoveState.Absent,"Actual diagnostic",[],null,null,false)).ToArray();
        var wizard=new TransferWizard(()=>Plan() with {Blocked="Choose moves",Moves=moves},(_,_)=>Assert.Fail("Must not write"));wizard.Refresh();
        int cancelled=0;var view=new TransferWizardFrame(wizard,_=>Text("Decisions"),Button,Text,()=>{},()=>cancelled++);
        Click(view,"WizardNext");Assert.Contains("2 choices remaining",Find<TextBlock>(view,"WizardProgress").Text);
        Assert.False(Find<Button>(view,"WizardNext").IsEnabled);Click(view,"WizardNext");Assert.Equal(TransferStep.Prepare,wizard.Step);
        Click(view,"WizardCancel");Assert.True(wizard.Cancelled);Assert.Equal(1,cancelled);
    }

    [Fact]
    public void LongLocalizedContentHasBoundedScrollingAndActionsOutsideIt()
    {
        var longText=string.Concat(Enumerable.Repeat("Très longue explication 日本語 Pokémon información ",200));
        var wizard=new TransferWizard(Plan,(_,_)=>{});wizard.Refresh();
        var view=new TransferWizardFrame(wizard,_=>Text(longText),Button,Text,()=>{},()=>{});
        var scroll=Find<ScrollViewer>(view,"WizardScroll");Assert.Equal(ScrollBarVisibility.Disabled,scroll.HorizontalScrollBarVisibility);
        Assert.Equal(ScrollBarVisibility.Auto,scroll.VerticalScrollBarVisibility);
        Assert.DoesNotContain(scroll.GetLogicalDescendants(),c=>c is Button {Name:"WizardNext"});
        var content=scroll.GetLogicalDescendants().OfType<TextBlock>().Single(t=>t.Text==longText);
        Assert.Equal(TextWrapping.Wrap,content.TextWrapping);Assert.Equal(longText,content.Text);
        Assert.True(Find<TextBlock>(view,"WizardHeading").Focusable);
        Assert.Equal("Destination",AutomationProperties.GetName(Find<TextBlock>(view,"WizardHeading")));
    }

    [Fact]
    public void FailedValidationReturnsToPrepareAndDisablesConfirmation()
    {
        var plan=Plan();var wizard=new TransferWizard(()=>plan,(_,_)=>Assert.Fail("Must not write"));wizard.Refresh();
        var view=new TransferWizardFrame(wizard,_=>Text("Full diagnostics remain in the page"),Button,Text,()=>{},()=>{});
        Click(view,"WizardNext");Click(view,"WizardNext");Find<CheckBox>(view,"TransferConsent").IsChecked=true;
        plan=plan with {Blocked="Destination changed"};Click(view,"WizardTransfer");
        Assert.Equal(TransferStep.Prepare,wizard.Step);Assert.False(Find<Button>(view,"WizardNext").IsEnabled);
        Assert.True(Find<TextBlock>(view,"WizardError").IsVisible);Assert.NotEqual(true,Find<CheckBox>(view,"TransferConsent").IsChecked);
    }

    [Fact]
    public void GenuineBlockerTakesPriorityOverPendingDecisionsWithoutHidingTheCount()
    {
        var move=new UniversalMoveReview(1,473,"Psyshock",10,0,UniversalMoveState.Absent,"",[],null,null,false);
        var plan=Plan() with {Blocked="Species unavailable",Moves=[move],Plan=new([
            new("species","Species",CompatibilityKind.Impossible,"Not in this game")],[move],[],null)};
        var wizard=new TransferWizard(()=>plan,(_,_)=>Assert.Fail("Must not write"));wizard.Refresh();
        var view=new TransferWizardFrame(wizard,_=>Text("Choices"),Button,Text,()=>{},()=>{},UiTheme.Light);
        Click(view,"WizardNext");
        Assert.Contains("1 choice remaining",Find<TextBlock>(view,"WizardProgress").Text);
        var status=Find<ContentControl>(view,"WizardStatus");
        Assert.Contains(status.GetLogicalDescendants().OfType<TextBlock>(),t=>t.Text!.Contains("Transfer blocked"));
        Assert.False(Find<Button>(view,"WizardNext").IsEnabled);
    }
}
