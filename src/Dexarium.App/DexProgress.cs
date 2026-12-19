using Dexarium.Presentation;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Dexarium.Completion;
using Dexarium.Domain;

namespace Dexarium.App;

public sealed partial class Shell
{
    string Silver=>light?"#47566A":"#CFD9E6";
    string Gold=>light?"#835300":"#FFCF61";
    string GoldFill=>light?"#FFEDB6":"#44351B";
    string SilverFill=>light?"#DFE6EF":"#2F3946";

    static string Award(DexState state)=>state switch {
        DexState.Complete=>"★ Living Dex complete",DexState.Collected=>"◆ Collected",
        DexState.Registered=>"● Registered",_=>"Unregistered"
    };

    Control Medal(DexState state)
    {
        bool gold=state is DexState.Complete or DexState.Collected;
        var tag=Box(Txt(Award(state),12,gold?Gold:state==DexState.Registered?Silver:P.Soft,true),
            4,gold?GoldFill:state==DexState.Registered?SilverFill:P.Rail);
        tag.HorizontalAlignment=HorizontalAlignment.Left;
        return tag;
    }

    Control DexMeter(string label,int count,int total,bool gold,HelpTopic topic)
    {
        string ink=gold?Gold:Silver;
        var bar=new ProgressBar {Minimum=0,Maximum=Math.Max(1,total),Value=count,Height=6,
            Background=Ink(gold?GoldFill:SilverFill),Foreground=Ink(ink)};
        AutomationProperties.SetName(bar,label);
        return Stack(4,Explain(Txt(label,13,ink,true),topic),
            Row(5,DisplayText(count.ToString("N0"),compact?24:28,ink),Caption($"/ {total:N0}"),
                Txt(count==total && total>0?"★":"",16,ink)),bar);
    }

    Control ProgressStrip(DexProgress group,DexMode mode)=>Columns("*,12,*,12,*",
        DexMeter("● Registered",group.Registered,group.SpeciesCount,false,HelpTopic.Registered),
        new Border(),DexMeter(mode switch { DexMode.Forms=>"◆ Forms collected",DexMode.Shiny=>"◆ Shinies collected",
            _=>"◆ Collected"},group.Owned,group.Total,true,mode switch { DexMode.Forms=>HelpTopic.Forms,DexMode.Shiny=>HelpTopic.ShinyDex,_=>HelpTopic.Collected }),
        new Border(),DexMeter("★ Living Dex",group.Complete,group.SpeciesCount,true,HelpTopic.LivingDex));

    Control SpeciesDetails(LivingEntry entry,DexMode mode,bool onlyBank,DexEntry? game=null,string? gender=null)
    {
        var species=entry.Species;
        bool shiny=mode==DexMode.Shiny;
        var form=entry.Form?.SpriteKey;
        var stage=new Grid {Height=compact?144:192};
        stage.Children.Add(new SpecimenStage(P));
        stage.Children.Add(SpriteImage(species.Number,entry.Name,form,shiny,compact?144:192,gender));
        var pane=Stack(9,Columns("*,Auto",Caption($"#{species.Number:D3}"),Caption($"GEN {species.Generation}")),
            Txt((shiny?"★ ":"")+entry.Name+(gender is null?"":$" · {gender}"),22,bold:true),stage,
            Explain(Medal(entry.State),AwardHelp(entry.State)));
        if(vm.Sprite(species.Number,form,shiny,gender).Asset.Species==0)pane.Children.Add(Txt("Sprite unavailable",13,P.Soft));
        if(game!=null)pane.Children.Add(Pair("Selected game",game.Owned?"Caught":game.Seen?"Seen":"Not seen"));
        if(species.Forms.Length>1)
            pane.Children.Add(Columns("*,Auto",Explain(Txt(shiny?"Shiny forms":"Forms",14,bold:true),HelpTopic.Forms),
                Caption($"{entry.FormsOwned} / {species.Forms.Length}",Gold)));
        pane.Children.Add(Rule());
        pane.Children.Add(Columns("*,Auto",Txt(mode==DexMode.National?"● Registered in":"● Species registered in",14,Silver,true),Caption(entry.Registrations.Length==1?"1 save":entry.Registrations.Length+" saves")));
        if(!entry.Registered)pane.Children.Add(Txt("No catch recorded",13,P.Soft));
        foreach(var r in entry.Registrations)
            pane.Children.Add(Stack(2,Txt($"{r.Game} · {r.Trainer}",14,bold:true),Code(r.Filename)));
        pane.Children.Add(Rule());
        pane.Children.Add(Columns("*,Auto",Txt(onlyBank?"◆ In Bank":"◆ In collection",14,Gold,true),
            Caption(entry.Copies.Length.ToString(),Gold)));
        if(!entry.Owned)pane.Children.Add(Explain(Txt(shiny?"Missing shiny":entry.Form!=null?"Missing form":"Missing",14,P.Soft),HelpTopic.Missing));
        foreach(var copy in entry.Copies)
        {
            string name=(copy.Shiny?"★ ":"")+copy.Nickname;
            pane.Children.Add(Press(Stack(3,Txt(name,14,bold:true),Txt(copy.Location,13,P.Soft)),
                "Open "+copy.Location,()=>Locate(copy),framed:true));
        }
        return Box(pane,12,P.Surface,true);
    }
}
