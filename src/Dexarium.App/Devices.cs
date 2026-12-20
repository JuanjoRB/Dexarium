using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Dexarium.Domain;
using Dexarium.Link;

namespace Dexarium.App;

public sealed partial class Shell
{
    Server? link;
    int devicesTab;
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
        var connection=Stack(16,Section("Connection","Shared by Send and Receive"),
            Txt("Use a trusted private network. Checkpoint sends the PIN and save over unencrypted HTTP.",14,P.Soft));
        var send=Stack(16,LinkSendControls());
        var receive=Stack(16,Section("Receive save from 3DS","Your game stays unchanged"),
            Txt("Connect your 3DS, then choose Send save in Dexarium Link. Received copies appear above the tabs for your review."));
        var attentionArea=Stack(0);
        var tabs=new DeviceTabs(send,receive,devicesTab,index=>devicesTab=index);
        var panel=Stack(16,DisplayText("Devices",26),Rule(),DeviceTabs.SharedLayout(attentionArea,connection,tabs));
        if(link is not {} session)
        {
            var addresses=Server.Addresses();
            if(previousLinkLog.Length>0)connection.Children.Add(CopyLog(()=>previousLinkLog));
            connection.Children.Add(Txt(linkMessage,16,P.Accent,true));
            if(addresses.Length==0)
            {
                connection.Children.Add(Txt("Connect to a private Wi-Fi or Ethernet network."));
                connection.Children.Add(Command("Refresh",Draw));
                return panel;
            }
            var address=Options("Local IP",addresses.Select(a=>a.ToString()).ToArray());
            var port=Input("Port",linkPort.ToString());
            var limit=Options("Upload limit",["512 KiB","1 MiB","2 MiB"],2);
            connection.Children.Add(Columns("*,120,140",Stack(6,Stamp("Local IP"),address),Stack(6,Stamp("Port"),port),Stack(6,Stamp("Limit"),limit)));
            connection.Children.Add(Txt("Start a five-minute session to receive a backup or stage a working copy on your 3DS SD card."));
            var mode=Options("Connection type",["Dexarium Link 3DS · encrypted","Checkpoint · legacy HTTP"],0);
            connection.Children.Add(mode);
            var start=Command("Start Link session",()=>BankAction(async ()=>{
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
            connection.Children.Add(start);
            return panel;
        }
        if(session.Active)
        {

            connection.Children.Add(Columns("*,*,*",Stack(5,Stamp("Local IP"),Code(linkMessage,P.Text)),
                Stack(5,Stamp("Port"),Code(linkPort.ToString(),P.Text)),
                session.Native?Stamp("Encrypted"):Stack(5,Stamp("PIN"),DisplayText(session.Pin,26))));
            if(session.Native && !session.Paired)
            {
                var qr=new PairingQr($"DX1|{linkMessage}|{session.Port}|{session.PairCode}")
                    {Width=222,Height=222,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Left};
                connection.Children.Add(Stack(6,Stamp("Press A on the 3DS and scan to pair"),qr,
                    Stamp("Manual code · changes every minute"),manualCode=DisplayText(session.ManualCode,26)));
            }
            connection.Children.Add(countdown=Txt(Remaining(session),16,P.Good,true));
        }
        connection.Children.Add(CopyLog(()=>session.DiagnosticLog));
        bool successful=session.State is ReceptionState.Connected or ReceptionState.Received;
        bool failed=session.State==ReceptionState.Failed;
        string label=session.State switch{
            ReceptionState.Connected=>"Connection established",ReceptionState.Received=>session.ReturnStaged?"Copies verified on SD":"Save received",
            ReceptionState.Failed=>"Connection or transfer failed",ReceptionState.Receiving=>session.Outgoing!=null?"Sending working copy":"Receiving save",
            ReceptionState.Pairing=>"Pairing",_=>"Receiver status"};
        connection.Children.Add(ReadableUi.Status(VisualTheme,successful?UiTone.Success:failed?UiTone.Error:UiTone.Information,label,session.Notice));
        if(failed)connection.Children.Add(new Expander{Header="Advanced details",Content=Txt(session.DiagnosticLog,13,P.Soft)});
        if(session.Outgoing is {} returning)
            send.Children.Add(ReadableUi.Status(VisualTheme,session.ReturnStaged?UiTone.Success:UiTone.Information,
                session.ReturnStaged?"Copies verified on SD":(returning.OriginalKnown?"Return ready · ":"Existing save ready · ")+returning.Layout.Game,
                "On 3DS: Transfer → Receive save → A to review and confirm. Keep the received copy for later. Live restoration is unavailable."));
        if(session.Pending is {} offer)
        {
            var a=offer.Report;
            var r=offer.Receipt;
            var review=Stack(12,
                Txt("Import needs your review",20,Gold,true),
                Txt("Review this save before adding it to your collection.",14,Gold),
                Rule(),
                Section(LinkTitles.Game(r,a.Format)??SaveTitles.Family(a.Format),"Copy checked"),
                Txt($"{a.Trainer} · ID {a.TrainerId:D5} · {a.PlayTime} · {a.Pokemon.Length} Pokémon",17,bold:true),
                new Expander{Header="Advanced details",Content=Caption($"{offer.Save.Length:N0} bytes · Sender reports {r.TitleName} {r.TitleId} · {r.BackupName} · {offer.Filename} · {r.Sender}")});
            if(offer.ExtraFiles>0)review.Children.Add(Txt("Keep the original ZIP before importing. Only the save enters your collection."));
            if(vm.Bank.Enabled)
                review.Children.Add(Command(offer.ExtraFiles>0?"Save ZIP and review import":"Review import",()=>BankAction(()=>ApproveLink(session,offer)),primary:true));
            else review.Children.Add(Txt("Open or create a collection, then return to Devices to review."));
            var attention=Box(review,16,GoldFill,true);
            attention.BorderBrush=Ink(Gold);
            attention.BorderThickness=new Avalonia.Thickness(4,1,1,1);
            attentionArea.Children.Add(attention);
        }
        connection.Children.Add(Command(session.Pending!=null?"Discard and stop":session.Active?"Stop receiving":"End session",()=>BankAction(()=>EndLink(session))));
        return panel;
    }

    Control LinkSendControls()
    {
        var available=vm.Saves;
        var panel=Stack(10,Section("Send save to 3DS","Copy to SD · restore separately"),
            Txt("Send a compatible save from this collection, or return a working copy to its original game. Your source file stays unchanged."));
        if(available.Length==0){panel.Children.Add(ReadableUi.Status(VisualTheme,UiTone.Information,"Add a save first","Import a compatible save into this collection. Link history is not required for Send existing save."));return panel;}
        var source=Options("Save to send",available.Select(s=>$"{s.Info.Game??SaveTitles.Family(s.Info.Format)} · {s.Info.Trainer}").ToArray());
        var kind=Options("Send workflow",["Send existing save to 3DS","Return to original game"]);
        var ids=LinkReturnLayouts.TitleIds;
        var destination=Options("Destination game",new[]{"Choose destination game…"}.Concat(ids.Select(id=>LinkReturnLayouts.Installed(id)!.Game)).ToArray());
        panel.Children.Add(Stack(8,Stamp("Save"),source,Stamp("Workflow"),kind,Stamp("Destination game"),destination));
        bool ready=link is {Active:true,Native:true,Pending:null,Outgoing:null};
        string reason=link==null?"Start an encrypted Link session above, then prepare this copy.":!link.Native?"Use the encrypted Dexarium Link 3DS mode to send copies.":!link.Active?"Start a new session to send a copy.":link.Outgoing!=null?"A copy is already prepared for this session.":link.Pending!=null?"Review the received save or start a new session first.":"Select a destination. Link checks the actual game and its current save before keeping a recovery copy.";
        var availability=new ContentControl();panel.Children.Add(availability);
        var send=Command("Review save to send",()=>BankAction(async ()=>{
            if(link is not {Active:true,Native:true,Pending:null,Outgoing:null} session)return;
            var archive=vm.PathName;var save=available[source.SelectedIndex];bool returning=kind.SelectedIndex==1;
            var copy=returning?vm.PrepareLinkReturn(save.Info.Id):vm.PrepareLinkSend(save.Info.Id,ids[destination.SelectedIndex-1]);
            if(!await Ask("Send this save to your 3DS?",Stack(10,Txt(copy.Layout.Game,20,bold:true),
                Txt($"Selected save · {save.Info.Trainer}",16),
                Txt(returning?"Return to the original game: its current save must still match the imported original.":"Send existing save: earlier console progress is unknown. This does not establish an original console history."),
                Txt("The copy and a recovery backup will be checked and kept on SD. Nothing is restored automatically.")),"Continue",370))return;
            if(!returning && !await Ask("Earlier console progress is unknown",Stack(10,
                Txt("Dexarium cannot compare this source with an original console save.",17,bold:true),
                Txt("The 3DS will inspect and back up its current save. Any later restoration needs a separate confirmation and a tested game adapter."),
                Txt("Your source stays unchanged. Receiving this copy does not replace game progress.")),"Prepare existing copy",370))return;
            if(link!=session || vm.PathName!=archive)return;
            session.QueueReturn(copy);Draw();
        }),primary:true);
        void Refresh(){
            bool returning=kind.SelectedIndex==1;destination.IsEnabled=!returning;
            string detail=reason;string? diagnostic=null;bool eligible=false;
            if(returning || destination.SelectedIndex>0){
                try{
                    var copy=returning?vm.PrepareLinkReturn(available[source.SelectedIndex].Info.Id):vm.PrepareLinkSend(available[source.SelectedIndex].Info.Id,ids[destination.SelectedIndex-1]);
                    eligible=true;
                    if(ready)detail=$"{copy.Layout.Game} · "+(copy.OriginalKnown?"The console can be compared with a known original.":"Earlier console progress is unknown. An explicit review is required.");
                }catch(Exception error) when(error is InvalidDataException or InvalidOperationException){diagnostic=error.Message;detail="This source cannot be sent to the selected game in this workflow. Your original is safe. Choose a matching game or review Advanced details.";}
            }
            send.IsEnabled=ready && eligible;
            availability.Content=diagnostic==null?ReadableUi.Status(VisualTheme,eligible?UiTone.Information:UiTone.Attention,"Send availability",detail):Stack(8,ReadableUi.Status(VisualTheme,UiTone.Attention,"Choose a compatible save",detail),new Expander{Header="Advanced details",Content=Txt(diagnostic,13,P.Soft)});
        }
        source.SelectionChanged+=(_,_)=>Refresh();kind.SelectionChanged+=(_,_)=>Refresh();destination.SelectionChanged+=(_,_)=>Refresh();Refresh();panel.Children.Add(send);
        return Box(panel,16,P.Surface,true);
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
