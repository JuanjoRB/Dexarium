using Avalonia.Controls;

namespace Dexarium.App.Tests;

[Collection("Readable controls")]
public class DeviceTabsTests
{
    [Fact]
    public void UsesBuiltInTabControlThemeInsteadOfAnUnstyledSubclass()
    {
        var tabs=new DeviceTabs(new TextBlock(),new TextBlock(),0,_=>{});
        Assert.Equal(new TabControl().StyleKey,tabs.StyleKey);
        Assert.Equal(typeof(TabControl),tabs.StyleKey);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void SeparatesWorkflowsAndRestoresSelectedTab(int selected)
    {
        var connection=new TextBlock{Text="Connected"};
        var send=new TextBlock{Text="Send a copy"};
        var receive=new TextBlock{Text="Review received copy"};
        var tabs=new DeviceTabs(send,receive,selected,_=>{});
        var items=tabs.Items.Cast<TabItem>().ToArray();
        Assert.Equal(new[]{"Send","Receive"},items.Select(i=>i.Header));
        Assert.Equal(selected,tabs.SelectedIndex);
        var pages=items.Select(i=>Assert.IsType<StackPanel>(i.Content)).ToArray();
        Assert.Contains(send,pages[0].Children);
        Assert.DoesNotContain(receive,pages[0].Children);
        Assert.Contains(receive,pages[1].Children);
        Assert.DoesNotContain(send,pages[1].Children);
        Assert.All(pages,page=>Assert.DoesNotContain(connection,page.Children));
    }

    [Fact]
    public void SwitchingRetainsConnectionAndWorkflowControls()
    {
        var connection=new TextBlock{Text="Session still paired"};
        var source=new TextBox{Text="Chosen working save"};
        var review=new TextBlock{Text="Pending import"};
        var changes=new List<int>();
        var tabs=new DeviceTabs(source,review,0,changes.Add);
        var pages=tabs.Items.Cast<TabItem>().Select(i=>(StackPanel)i.Content!).ToArray();
        var attention=new StackPanel();
        var layout=DeviceTabs.SharedLayout(attention,connection,tabs);
        attention.Children.Add(new TextBlock{Text="Import needs your review"});
        tabs.SelectedIndex=1;
        Assert.Equal(new Control[]{attention,connection,tabs},layout.Children);
        tabs.SelectedIndex=0;
        Assert.Equal(new Control[]{attention,connection,tabs},layout.Children);
        Assert.Same(source,pages[0].Children[0]);
        Assert.Same(review,pages[1].Children[0]);
        Assert.Equal("Chosen working save",source.Text);
        Assert.Equal("Session still paired",connection.Text);
        Assert.Equal(new[]{1,0},changes);
    }
}
