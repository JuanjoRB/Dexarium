using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Dexarium.App;

[CollectionDefinition("Readable controls",DisableParallelization=true)]
public class ReadableControlsCollection;

[Collection("Readable controls")]
public class ReadableUiTests
{
    static double Luminance(string hex)
    {
        double Channel(int start){double c=Convert.ToByte(hex.Substring(start,2),16)/255d;return c<=0.04045?c/12.92:Math.Pow((c+0.055)/1.055,2.4);}
        return 0.2126*Channel(1)+0.7152*Channel(3)+0.0722*Channel(5);
    }
    static double Contrast(string a,string b){double x=Luminance(a),y=Luminance(b);return (Math.Max(x,y)+0.05)/(Math.Min(x,y)+0.05);}
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void SemanticTextAndFocusPairsMeetMeasuredContrastTargets(bool light)
    {
        var theme=light?UiTheme.Light:UiTheme.Dark;
        foreach(var tone in Enum.GetValues<UiTone>()){
            var color=theme.Color(tone);Assert.True(Contrast(color.Foreground,color.Background)>=4.5);
            Assert.True(Contrast(color.Foreground,theme.Ground)>=4.5);
            Assert.True(Contrast(color.Foreground,theme.Surface)>=4.5);
        }
        foreach(var background in new[]{theme.Ground,theme.Surface}){
            Assert.True(Contrast(theme.Text,background)>=4.5);Assert.True(Contrast(theme.Secondary,background)>=4.5);
            Assert.True(Contrast(theme.Information.Foreground,background)>=3);Assert.True(Contrast(theme.Line,background)>=3);
        }
        Assert.True(Contrast(theme.OnPrimary,theme.Primary)>=4.5);
    }
    [Theory]
    [InlineData(UiTone.Success,"Checks passed")]
    [InlineData(UiTone.Attention,"Suggested · not selected")]
    [InlineData(UiTone.Error,"Transfer blocked")]
    [InlineData(UiTone.Information,"Original information preserved")]
    public void StatusAlwaysIncludesTextAndAnAccessibleName(UiTone tone,string label)
    {
        var card=ReadableUi.Status(UiTheme.Light,tone,label,"What the user needs to know.");
        Assert.Contains(label,AutomationProperties.GetName(card));
        var title=card.GetLogicalDescendants().OfType<TextBlock>().First();
        Assert.Contains(label,title.Text);Assert.StartsWith(UiTheme.Light.Color(tone).Symbol,title.Text);
        Assert.Equal(ReadableUi.BodyFont,title.FontFamily);Assert.Equal(TextWrapping.Wrap,title.TextWrapping);
    }
    [Fact]
    public void ComparisonKeepsEachValueReasonAndPreservationOnSeparateWrappedRows()
    {
        string longValue=string.Concat(Enumerable.Repeat("Longue valeur 日本語 Pokémon ",50));
        var card=ReadableUi.Comparison(UiTheme.Dark,"Attack",longValue,"15","Uses the destination's scale.","Earlier value saved");
        var text=card.GetLogicalDescendants().OfType<TextBlock>().ToArray();
        foreach(var value in new[]{"Attack","Original",longValue,"Destination","15","Uses the destination's scale."})Assert.Contains(text,t=>t.Text==value);
        Assert.Contains(text,t=>t.Text!.Contains("Earlier value saved"));
        Assert.Equal(FontWeight.Normal,text.Single(t=>t.Text==longValue).FontWeight);
        Assert.All(text,t=>{Assert.Equal(ReadableUi.BodyFont,t.FontFamily);Assert.Equal(TextWrapping.Wrap,t.TextWrapping);Assert.True(t.LineHeight>=t.FontSize*1.4);Assert.True(t.MaxWidth<=660);});
    }
    [Fact]
    public void DetailGroupsBuildOnlyOnExpansionAndRetainFullContent()
    {
        int builds=0;var fold=ReadableUi.Fold(UiTheme.Light,"Natural stats · 6",()=>{builds++;return ReadableUi.Text("Full values",UiTheme.Light);});
        Assert.Null(fold.Content);Assert.Equal(0,builds);fold.IsExpanded=true;
        Assert.Equal(1,builds);Assert.Equal("Full values",((TextBlock)fold.Content!).Text);
        fold.IsExpanded=false;fold.IsExpanded=true;Assert.Equal(1,builds);
    }
}
