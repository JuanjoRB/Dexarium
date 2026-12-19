using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Dexarium.Domain;
using Dexarium.Link;

namespace Dexarium.App;

public sealed partial class Shell
{
    Server? link;
    string? receivingArchive;
    long receivingContext;
    void MaintainLinkArchive()
    {
        if(receivingArchive==vm.PathName)return;
        receivingArchive=vm.PathName;
        receivingContext++;
        if(link is {} session)_=EndLink(session);
    }
    string previousLinkLog="";
    Control CopyLog(Func<string> log)=>Command("Copy receiver log",()=>BankAction(async ()=>{
        if(Clipboard is {} clipboard)await clipboard.SetTextAsync(log());
    }));
    TextBlock? manualCode;
    bool changingLink;
    bool importingLink;
    string linkMessage="Off";
    int linkPort=8000;
    TextBlock? countdown;
    static string Remaining(Server session)
    {
        var remaining=session.Expires-DateTimeOffset.UtcNow;
        return $"{(session.Native?"Dexarium Link 3DS":"Checkpoint → Send")} · {remaining.Minutes}:{remaining.Seconds:D2} remaining";
    }

    Control Devices()
    {
        if(!vm.DevicesAvailable)return Welcome();
        var panel=Stack(16,DisplayText("Devices",26),Rule(),Section("Dexarium Link","Receive only"),
            Txt("Use a trusted private network. Checkpoint sends the PIN and save over unencrypted HTTP.",14,P.Soft));
        if(link is not {} session)
        {
            var addresses=Server.Addresses();
            if(previousLinkLog.Length>0)panel.Children.Add(CopyLog(()=>previousLinkLog));
            panel.Children.Add(Txt(linkMessage,16,P.Accent,true));
            if(addresses.Length==0)
            {
                panel.Children.Add(Txt("Connect to a private Wi-Fi or Ethernet network."));
                panel.Children.Add(Command("Refresh",Draw));
                return panel;
            }
            var address=Options("Local IP",addresses.Select(a=>a.ToString()).ToArray());
            var port=Input("Port",linkPort.ToString());
            var limit=Options("Upload limit",["512 KiB","1 MiB","2 MiB"],2);
            panel.Children.Add(Columns("*,120,140",Stack(6,Stamp("Local IP"),address),Stack(6,Stamp("Port"),port),Stack(6,Stamp("Limit"),limit)));
            panel.Children.Add(Txt("Start a five-minute session to receive one backup into this collection."));
            var mode=Options("Receiver",["Dexarium Link 3DS · encrypted","Checkpoint · legacy HTTP"],0);
            panel.Children.Add(mode);
            var start=Command("Start receiving",()=>BankAction(async ()=>{
                if(changingLink || link!=null || !vm.DevicesAvailable)return;
                var context=receivingContext;
                if(!int.TryParse(port.Text,out var value) || value is <1024 or >65535)
                {linkMessage="Choose a port from 1024 to 65535.";Draw();return;}
                changingLink=true;
                try
                {
                    linkPort=value;
                    var ip=addresses[address.SelectedIndex];
                    var started=await Server.Start(ip,value,524288<<limit.SelectedIndex,native:mode.SelectedIndex==0);
                    if(!vm.DevicesAvailable || context!=receivingContext){
                        await started.DisposeAsync();
                        return;
                    }
                    link=started;
                    linkMessage=ip.ToString();
                    WatchLink(link);
                }
                catch(Exception ex){linkMessage="Could not start Link · "+ex.Message;}
                finally {changingLink=false;Draw();}
            }),primary:true);
            start.IsEnabled=!changingLink;
            panel.Children.Add(start);
            return panel;
        }
        if(session.Active)
        {

            panel.Children.Add(Columns("*,*,*",Stack(5,Stamp("Local IP"),Code(linkMessage,P.Text)),
                Stack(5,Stamp("Port"),Code(linkPort.ToString(),P.Text)),
                session.Native?Stamp("Encrypted"):Stack(5,Stamp("PIN"),DisplayText(session.Pin,26))));
            if(session.Native && !session.Paired)
            {
                var qr=new PairingQr($"DX1|{linkMessage}|{session.Port}|{session.PairCode}")
                    {Width=222,Height=222,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Left};
                panel.Children.Add(Stack(6,Stamp("Press A on the 3DS and scan to pair"),qr,
                    Stamp("Manual code · changes every minute"),manualCode=DisplayText(session.ManualCode,26)));
            }
            panel.Children.Add(countdown=Txt(Remaining(session),16,P.Good,true));
        }
        panel.Children.Add(CopyLog(()=>session.DiagnosticLog));
        bool successful=session.State is ReceptionState.Connected or ReceptionState.Received;
        bool failed=session.State==ReceptionState.Failed;
        string color=successful?P.Good:failed?P.Accent:P.Text;
        string label=session.State switch{
            ReceptionState.Connected=>"Connection established",ReceptionState.Received=>"Save received",
            ReceptionState.Failed=>"Connection or transfer failed",ReceptionState.Receiving=>"Receiving save",
            ReceptionState.Pairing=>"Pairing",_=>"Receiver status"};
        var notice=Box(Stack(6,Txt(label,18,color,true),Txt(session.Notice,15,color)),12,P.Surface,true);
        notice.BorderBrush=Ink(color);
        panel.Children.Add(notice);
        if(session.Pending is {} offer)
        {
            var a=offer.Report;
            var r=offer.Receipt;
            var review=Stack(12,
                Txt("Import needs your review",20,Gold,true),
                Txt("Review this save before adding it to your collection.",14,Gold),
                Rule(),
                Section(LinkTitles.Game(r,a.Format)??SaveTitles.Family(a.Format),$"{offer.Save.Length:N0} bytes"),
                Txt($"{a.Trainer} · ID {a.TrainerId:D5} · {a.PlayTime} · {a.Pokemon.Length} Pokémon",17,bold:true),
                Caption($"Sender reports {r.TitleName} {r.TitleId} · {r.BackupName} · {offer.Filename} · {r.Sender}"));
            if(offer.ExtraFiles>0)review.Children.Add(Txt("Keep the original ZIP before importing. Only the save enters your collection."));
            if(vm.Bank.Enabled)
                review.Children.Add(Command(offer.ExtraFiles>0?"Save ZIP and review import":"Review import",()=>BankAction(()=>ApproveLink(session,offer)),primary:true));
            else review.Children.Add(Txt("Open or create a collection, then return to Devices to review."));
            var attention=Box(review,16,GoldFill,true);
            attention.BorderBrush=Ink(Gold);
            attention.BorderThickness=new Avalonia.Thickness(4,1,1,1);
            panel.Children.Add(attention);
        }
        panel.Children.Add(Command(session.Pending!=null?"Discard and stop":session.Active?"Stop receiving":"End session",()=>BankAction(()=>EndLink(session))));
        return panel;
    }

    void WatchLink(Server session)
    {
        var last=session.Status;
        var lastState=session.State;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=(_,_)=>{
            if(session!=link || !IsVisible){timer.Stop();return;}
            if(!session.Active)timer.Stop();
            if(vm.Page!="Devices" || importingLink)return;
            if(last!=session.Status || lastState!=session.State || !session.Active)
            {
                last=session.Status;
                lastState=session.State;
                Draw();
            }
            else if(countdown!=null)countdown.Text=Remaining(session);
            if(session.Native && manualCode!=null)manualCode.Text=session.ManualCode;
        };
        timer.Start();
    }

    async Task EndLink(Server session)
    {
        if(session!=link)return;
        link=null;
        linkMessage="Off";
        await session.DisposeAsync();
        previousLinkLog=session.DiagnosticLog;
        Draw();
    }

    async Task ApproveLink(Server session,Offer offer)
    {
        if(importingLink || session!=link || vm.PathName==null)return;
        importingLink=true;
        try
        {
            var archive=vm.PathName;
            var game=LinkTitles.Game(offer.Receipt,offer.Report.Format)??SaveTitles.Family(offer.Report.Format);
            if(!await Ask("Import received save?",Stack(10,Txt(game,18,bold:true),
                Txt($"{offer.Report.Trainer} · {offer.Filename}",16),
                Txt("Destination · "+Path.GetFileName(archive)),Txt("Matching saves will be reviewed before any replacement.")),"Continue",310))return;
            if(offer.ExtraFiles>0)
            {
                var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Keep complete Checkpoint backup",SuggestedFileName="Checkpoint.zip"});
                if(file?.TryGetLocalPath() is not string path)return;
                using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                await output.WriteAsync(offer.Payload);
                output.Flush(true);
            }
            if(link!=session || archive!=vm.PathName)return;
            bool accepted=false;
            vm.Run(()=>{vm.ImportReceived(offer.Filename,offer.Save,offer.Receipt);accepted=true;},"Received save imported.");
            if(!accepted)return;
            await EndLink(session);
            await ResolveSaveConflict();
        }
        finally {importingLink=false;}
    }
}
