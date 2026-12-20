using System.Text;
using System.Globalization;
namespace Dexarium.Domain;

// Wire format identifiers are versioned independently of display labels.
public static class LinkReturnLayouts
{
    public static string[] TitleIds=>["0004000000055D00","0004000000055E00","000400000011C400","000400000011C500","0004000000164800","0004000000175E00","00040000001B5000","00040000001B5100","0004000000171000","0004000000171100","0004000000171200","0004000000172600","0004000000172700","0004000000172800"];
    public sealed record Layout(string Game,string Format,byte Code,int Size,string Filename);
    public static Layout? Installed(string title)=>title.ToUpperInvariant() switch {
        "0004000000055D00"=>new("X","3ds-x",1,0x65600,"main"),
        "0004000000055E00"=>new("Y","3ds-y",2,0x65600,"main"),
        "000400000011C400"=>new("Omega Ruby","3ds-or",3,0x76000,"main"),
        "000400000011C500"=>new("Alpha Sapphire","3ds-as",4,0x76000,"main"),
        "0004000000164800"=>new("Sun","3ds7-sn",5,0x6BE00,"main"),
        "0004000000175E00"=>new("Moon","3ds7-mn",6,0x6BE00,"main"),
        "00040000001B5000"=>new("Ultra Sun","3ds7-us",7,0x6CC00,"main"),
        "00040000001B5100"=>new("Ultra Moon","3ds7-um",8,0x6CC00,"main"),
        _=>LinkTitles.VirtualConsole(title) is {} vc?new(vc.Game,vc.Format,(byte)(title.ToUpperInvariant() switch {
            "0004000000171000"=>9,"0004000000171100"=>10,"0004000000171200"=>11,
            "0004000000172600"=>12,"0004000000172700"=>13,_=>14}),vc.Size,vc.Filename):null};
    // Read support does not qualify a live writer. No adapter has hardware qualification yet.
    public static bool LiveRestoreEnabled=>false;
}

public sealed class LinkReturnCopy
{
    readonly byte[] payload;
    public string TitleId {get;}
    public string BaselineHash {get;}
    public string WorkingHash {get;}
    public bool OriginalKnown=>BaselineHash.Length==64;
    public string Trainer {get;}
    public LinkReturnLayouts.Layout Layout {get;}
    public byte[] CopyBytes()=>(byte[])payload.Clone();
    public LinkReturnCopy(string title,string baselineHash,byte[] working):this(title,baselineHash,working,"",false){}
    public static LinkReturnCopy Existing(string title,byte[] working)=>new(title,"",working,"",true);
    public LinkReturnCopy WithTrainer(string trainer)=>new(TitleId,BaselineHash,payload,trainer,!OriginalKnown);
    public LinkReturnCopy Snapshot()=>new(TitleId,BaselineHash,payload,Trainer,!OriginalKnown);
    LinkReturnCopy(string title,string baselineHash,byte[] working,string trainer,bool existing)
    {
        TitleId=title.ToUpperInvariant();
        Layout=LinkReturnLayouts.Installed(TitleId)??throw new InvalidDataException("This title has no verified staging layout.");
        if((!existing || baselineHash.Length!=0) && (baselineHash.Length!=64 || !baselineHash.All(char.IsAsciiHexDigit)) || working.Length!=Layout.Size)
            throw new InvalidDataException("Return size or imported save fingerprint is invalid.");
        Trainer=Encoding.UTF8.GetByteCount(trainer)<=64 && !trainer.Any(c=>char.IsControl(c) || char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)?trainer:"";
        BaselineHash=baselineHash.ToLowerInvariant();payload=(byte[])working.Clone();WorkingHash=Digest.Hash(payload);
    }
}
