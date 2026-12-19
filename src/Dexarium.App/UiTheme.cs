namespace Dexarium.App;

public enum UiTone { Neutral, Success, Attention, Error, Information }
public record UiColor(string Foreground,string Background,string Symbol);
public record UiTheme(string Ground,string Surface,string Text,string Secondary,string Line,string Primary,string OnPrimary,
    UiColor Success,UiColor Attention,UiColor Error,UiColor Information)
{
    public static UiTheme Light {get;}=new("#F6F3EA","#FFFDF5","#222826","#525D59","#7D878B","#293F4D","#FFFFFF",
        new("#23613E","#E9F4EC","✓"),new("#875000","#FFF2D9","!"),new("#A02B24","#FCEDEA","×"),new("#1F577A","#EAF3FA","i"));
    public static UiTheme Dark {get;}=new("#171A1C","#23282A","#F1EDDF","#B2BBB7","#667579","#ADC6D9","#12212D",
        new("#9DD6AE","#20362B","✓"),new("#F3C66E","#3B301F","!"),new("#FFAAA1","#402625","×"),new("#A1C9EA","#1E3041","i"));
    public UiColor Color(UiTone tone)=>tone switch {
        UiTone.Success=>Success,UiTone.Attention=>Attention,UiTone.Error=>Error,UiTone.Information=>Information,
        _=>new(Text,Surface,"•")};
}
