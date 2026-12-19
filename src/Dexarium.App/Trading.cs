using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Dexarium.Application;
using Dexarium.Domain;

namespace Dexarium.App;

public sealed partial class Shell
{
    Image TradeSprite(Monster m,int size=96)=>SpriteImage(m.Species,m.Name,m.Form,m.Shiny,size,m.Observations?.Gender);
    static string TradeName(Monster m)=>string.IsNullOrEmpty(m.Nickname) || m.Nickname.Equals(m.Name,StringComparison.OrdinalIgnoreCase)
        ?m.Name:$"{m.Nickname} · {m.Name}";

    async Task TradeDialog()
    {
        var saves=vm.Saves;
        var labels=saves.Select((s,i)=>$"{i+1:D2} · {s.Info.Display()} · {s.Info.Trainer} · {s.Info.Filename}").ToArray();
        (Control View,Func<SourceSlot> Pick) Picker(int index)
        {
            string title=index==0?"Trainer A":"Trainer B";
            var game=Options(title,labels,index);
            var party=Options(title+" party",[]);
            var image=new ContentControl();
            Monster[] members=[];
            void Refresh()
            {
                var save=saves[game.SelectedIndex];
                members=vm.Details(save).Pokemon.Where(m=>m.Box==0 && !m.IsEgg).ToArray();
                party.ItemsSource=members.Select(m=>$"{m.Slot:D2} · {TradeName(m)} · Lv. {m.Observations?.Level}").ToArray();
                party.SelectedIndex=members.Length>0?0:-1;
                ShowMember();
            }
            void ShowMember()=>image.Content=party.SelectedIndex>=0 && party.SelectedIndex<members.Length?TradeSprite(members[party.SelectedIndex],72):null;
            game.SelectionChanged+=(_,_)=>Refresh();
            party.SelectionChanged+=(_,_)=>ShowMember();
            Refresh();
            return (Columns("80,*",image,Stack(6,Stamp(title),game,party)),()=>
                party.SelectedIndex<0?throw new InvalidOperationException("Choose a hatched Pokémon."):
                new(saves[game.SelectedIndex].Info.Id,0,members[party.SelectedIndex].Slot));
        }
        var left=Picker(0);
        var right=Picker(1);
        if(!await Ask("Link trade",Stack(14,Txt("Exchange one party member from each working save. Bring two hatched Pokémon each."),
            left.View,Rule(),right.View),"Preview trade",486))return;
        var plan=Bank.PreviewTrade(left.Pick(),right.Pick());
        Control Leg(TradeLeg leg,TradeLeg partner)=>Stack(5,
            Txt($"{leg.Trainer} · {leg.Game}  →  {partner.Trainer} · {partner.Game}",16,P.Accent,true),
            Columns("72,*,72",TradeSprite(leg.Sent,64),Stack(4,Txt(TradeName(leg.Sent)+" → "+leg.Result.Name,16,bold:true),
                Txt(leg.Effects,14,P.Soft)),TradeSprite(leg.Result,64)));
        var unlocked=new CheckBox {Content="Both games have unlocked this trade facility."};
        var quiet=new CheckBox {Content="Mute"};
        var still=new CheckBox {Content="Reduced motion"};
        var body=Stack(10,Leg(plan.Left,plan.Right),Rule(),Leg(plan.Right,plan.Left),Rule(),
            Txt("Both parties close gaps. Arrivals join last. Originals stay archived.",14),
            Txt("Confirm in-game access, including Bill’s waiting period for Time Capsule trades.",14,P.Soft),
            unlocked,Row(18,still,quiet));
        if(!await Ask("Confirm exchange",body,"Trade now",578,b=>{
            b.IsEnabled=false;
            unlocked.IsCheckedChanged+=(_,_)=>b.IsEnabled=unlocked.IsChecked==true;
        }))return;
        bool confirmed=unlocked.IsChecked==true, reduced=still.IsChecked==true, mute=quiet.IsChecked==true;
        // Let the confirmation window finish its native close before opening another sheet.
        await Dispatcher.UIThread.InvokeAsync(()=>{},DispatcherPriority.Background);
        Bank.Trade(plan,confirmed); // publishes and reopens both working saves or throws
        string message="Both saves verified · trade complete";
        try { await PlayTrade(plan.Left,plan.Right,reduced,mute); }
        catch(Exception ex)
        {
            Console.Error.WriteLine(ex);
            message="Trade saved · playback failed · "+ex.Message;
        }
        finally { vm.BankChanged(message); }
    }

    // Playback has no library reference, transaction callback, or retry path.
    async Task PlayTrade(TradeLeg a,TradeLeg b,bool reduced,bool mute,Action<Window,Canvas,Button>? inspect=null)
    {
        const int width=528,travel=416;
        var stage=new Canvas {Width=width,Height=224,Background=Ink(P.Surface),ClipToBounds=true};
        var dialog=new Window {Title="Link trade",Width=576,Height=454,CanResize=false,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Ink(P.Ground),RequestedThemeVariant=RequestedThemeVariant};
        var title=Txt("Link established",24,P.Accent,true);
        var status=Txt($"{a.Sent.Name}   ⇄   {b.Sent.Name}",17,bold:true);
        var done=Command("Done",()=>dialog.Close(),primary:true);
        done.IsVisible=false;
        done.HorizontalAlignment=HorizontalAlignment.Center;
        T Add<T>(T control,int x,int y) where T:Control
        {
            Canvas.SetLeft(control,x);
            Canvas.SetTop(control,y);
            stage.Children.Add(control);
            return control;
        }
        Border PixelAt(int x,int y,int w,int h,string color)=>Add(new Border{Width=w,Height=h,Background=Ink(color)},x,y);
        for(int lane=0;lane<2;lane++)
        {
            int y=lane==0?100:212;
            for(int i=0;i<32;i++)PixelAt(8+i*16,y,12,4,P.Line);
            foreach(int x in new[]{8,508})PixelAt(x,y-4,12,12,lane==0?P.Accent:P.Good);
        }
        var legs=new[]{a,b};
        var sent=new[]{Add(TradeSprite(a.Sent),8,0),Add(TradeSprite(b.Sent),424,112)};
        var results=new[]{Add(TradeSprite(a.Result),424,0),Add(TradeSprite(b.Result),8,112)};
        foreach(var image in results)image.IsVisible=false;
        var evolving=Enumerable.Range(0,2).Where(i=>legs[i].Sent.Species!=legs[i].Result.Species).ToArray();
        var sparks=Enumerable.Range(0,16).Select(i=>PixelAt(0,0,6,6,i%2==0?P.Accent:P.Good)).ToArray();
        foreach(var dot in sparks)dot.IsVisible=false;
        dialog.Content=Box(Stack(10,title,Columns("*,*",Txt(a.Trainer+" · "+a.Game,15,bold:true),
            new Border{HorizontalAlignment=HorizontalAlignment.Right,Child=Txt(b.Trainer+" · "+b.Game,15,bold:true)}),stage,status,done),20);
        bool complete=false, closed=false;
        Exception? failure=null;
        TimeSpan? previous=null;
        double seconds=0;
        int last=-1;
        void Frame()
        {
            double fraction=reduced?(seconds<3?0:1):Math.Clamp((seconds-1)/4,0,1);
            int shift=8*(int)Math.Round(52*fraction);
            Canvas.SetLeft(sent[0],8+shift);
            Canvas.SetLeft(sent[1],8+travel-shift);
            int phase=seconds<1?0:seconds<5?1:seconds<6?2:3+(int)((seconds-6)/2.4);
            bool finished=phase>=3+evolving.Length;
            int active=phase>=3 && !finished?evolving[phase-3]:-1;
            double t=seconds-6-(phase-3)*2.4;
            if(phase!=last)
            {
                last=phase;
                if(!mute && phase!=1)_=TradeChime(finished?784:phase==0?392:523);
                title.Text=finished?"★   Trade complete!   ★":phase switch {
                    0=>"Link established",1=>"Crossing the link",2=>"Arrivals confirmed",_=>legs[active].Sent.Name+" is evolving!"};
                if(phase>=2)status.Text=$"{a.Trainer} received {b.Sent.Name}  ·  {b.Trainer} received {a.Sent.Name}";
            }
            for(int i=0;i<2;i++)
            {
                int order=Array.IndexOf(evolving,i);
                bool reveal=phase>=2 && (order<0 || phase>3+order || active==i && t>=1.25);
                sent[i].IsVisible=!reveal;
                results[i].IsVisible=reveal;
                sent[i].Opacity=results[i].Opacity=active<0 || active==i?1:0.4;
            }
            if(active>=0 && t>=1.25)status.Text=$"{legs[active].Sent.Name} evolved into {legs[active].Result.Name}!";
            for(int i=0;i<sparks.Length;i++)
            {
                var dot=sparks[i];
                dot.IsVisible=active>=0 || finished;
                if(!dot.IsVisible)continue;
                double angle=i*Math.PI/8;
                double radius=reduced?48:20+32*(t%0.6)/0.6;
                Canvas.SetLeft(dot,finished?16+32*i:(active==0?472:56)+4*Math.Round(radius*Math.Cos(angle)/4));
                Canvas.SetTop(dot,finished?104+(i%2)*8:(active==0?48:160)+4*Math.Round(radius*Math.Sin(angle)/4));
            }
            if(!finished)return;
            complete=true;
            status.Text=$"{a.Trainer} + {b.Result.Name}    ·    {b.Trainer} + {a.Result.Name}";
            done.IsVisible=true;
            done.Focus();
        }
        void RenderFrame(TimeSpan timestamp)
        {
            if(closed || complete)return;
            try
            {
                // Count visible frames only. A delayed first paint or suspended app cannot skip the exchange.
                if(previous is {} lastFrame)
                    seconds+=Math.Clamp((timestamp-lastFrame).TotalSeconds,0,0.1);
                previous=timestamp;
                Frame();
                if(!complete)dialog.RequestAnimationFrame(RenderFrame);
            }
            catch(Exception ex)
            {
                failure=ex;
                complete=true;
                dialog.Close();
            }
        }
        dialog.Closing+=(_,e)=>{if(!complete && e.CloseReason==WindowCloseReason.WindowClosing)e.Cancel=true;};
        dialog.Opened+=(_,_)=>{
            dialog.RequestAnimationFrame(RenderFrame);
            inspect?.Invoke(dialog,stage,done);
        };
        dialog.Closed+=(_,_)=>closed=true;
        await dialog.ShowDialog(this);
        if(failure!=null)throw new InvalidOperationException("Trade animation failed.",failure);
    }

    static async Task TradeChime(int pitch)
    {
        if(!OperatingSystem.IsMacOS())return;
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".wav");
        try
        {
            const int rate=16000,length=4000;
            using(var output=new BinaryWriter(File.Open(file,FileMode.CreateNew)))
            {
                output.Write("RIFF"u8);output.Write(36+length);output.Write("WAVEfmt "u8);
                output.Write(16);output.Write((short)1);output.Write((short)1);
                output.Write(rate);output.Write(rate);output.Write((short)1);output.Write((short)8);
                output.Write("data"u8);output.Write(length);
                for(int i=0;i<length;i++)
                {
                    int n=i%(length/2);
                    int wave=n*(i<length/2?pitch:pitch*3/2)*2/rate%2;
                    output.Write((byte)(128+(wave==0?1:-1)*(length/2-n)/140));
                }
            }
            using var player=Process.Start(new ProcessStartInfo("/usr/bin/afplay"){UseShellExecute=false,ArgumentList={file}});
            if(player!=null)await player.WaitForExitAsync();
        }
        catch(Exception) { /* Audio is optional. */ }
        finally { try { File.Delete(file); } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { } }
    }
}
