using Dexarium.Application;
using Dexarium.Completion;
using Dexarium.Domain;
using Dexarium.SpriteCatalog;
using System.ComponentModel;

namespace Dexarium.Presentation;

public sealed partial class Workspace(Library library, IProfile profile, ISpriteCatalog sprites) : INotifyPropertyChanged
{
    public BankModel Bank { get; } = new(library);
    public void BankChanged(string message)
    {
        reports.Clear();
        if(Selected!=null)Select(Saves.Single(s=>s.Info.Id==Selected.Info.Id));
        Record(message);
        RefreshRecovery();
        Run(()=>{},message);
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Page { get; private set; } = "Dashboard";
    public string Status { get; private set; } = "Create or open a collection to begin.";
    public string? PathName => library.PathName;
    public bool DevicesAvailable=>PathName!=null;
    public LinkReturnCopy PrepareLinkReturn(Guid id)=>library.PrepareLinkReturn(id);
    public LinkReturnCopy PrepareLinkSend(Guid id,string title)=>library.PrepareLinkSend(id,title);
    public Original[] Saves => library.Current?.Saves ?? [];
    public Original[] AllSaves=>library.Current?.AllSaves??[];
    public Original[] Retained=>library.Current?.Retained??[];
    public SaveConflict? Conflict=>library.Conflict;
    public bool Referenced(Guid id)=>library.Current!.References(id);

    public void RemoveSave(Guid id,bool permanent)
    {
        library.RemoveSave(id,permanent);
        RefreshSaves(Saves.FirstOrDefault(),"Removed save");
    }
    public void DeleteSavePermanently(Guid id)
    {
        library.DeleteSavePermanently(id);
        RefreshSaves(Saves.FirstOrDefault(),"Deleted save permanently");
    }
    public void RestoreSave(Guid id)
    {
        library.RestoreSave(id);
        RefreshSaves(Saves.Single(s=>s.Info.Id==id),"Restored save");
    }
    public void ResolveImport(Guid? target)
    {
        if(target.HasValue)library.Overwrite(target.Value);
        else library.KeepBoth();
        RefreshSaves(Saves.Last(),target.HasValue?"Previous save retained":"Kept both saves");
    }
    void RefreshSaves(Original? save,string action)
    {
        reports.Clear();
        Bank.Reset();
        Select(save);
        Page="Saves";
        RefreshRecovery();
        Record(action);
    }
    public Duplicate? Pending { get; private set; }
    public Original? Selected { get; private set; }
    public Analysis? Report { get; private set; }
    IEnumerable<Capability> Games => Registry.Default.Games.Where(g => g.Format == Report?.Format && g.Readable);
    public IEnumerable<string?> TitleOptions => Games.Select(g => (string?)g.Game).Prepend(null);
    public string[] Metrics => Report == null ? [] : Report.Format.StartsWith("gba-") || Report.Format.StartsWith("ds-") || Report.Format.StartsWith("3ds") ?
        [$"{(Report.Format.StartsWith("3ds7-")?"Alola":"National")} Pokédex · {Report.Dex.Count(d=>d.Owned)} of {Report.Dex.Length} registered",
         $"{Report.Pokemon.Where(m=>!m.IsEgg).Select(m=>m.Species).Distinct().Count()} unique species in party and PC",
         "Game registration is separate from current ownership."] : Games.Any(g => g.Profile == profile.Id)
        ? profile.Report(Report) : ["Unverified progress", "No matching profile"];
    public Sprite Sprite(int id, string? form = null, bool shiny = false,string? gender=null) => sprites.GetSprite(id,form,shiny,gender:gender);

    readonly Dictionary<Guid,Analysis> reports = [];
    public LegalityEntry[] ScanLegality(Original save)=>library.ScanLegality(save);
    public LegalityResult CheckSlot(Monster member)=>library.CheckSlot(Selected!,Report!,member);
    public Analysis Details(Original s)
    {
        if (!reports.TryGetValue(s.Info.Id,out var value))
            reports[s.Info.Id] = value = library.Analyze(s);
        return value;
    }
    readonly List<(string Time,string Action)> history = [];
    public IReadOnlyList<(string Time,string Action)> Activity => history;
    void Record(string action)
    {
        history.Insert(0,(DateTime.Now.ToString("HH:mm"),action));
        if (history.Count>8) history.RemoveAt(8);
    }
    public string Recovery { get; private set; } = "Unknown";
    void RefreshRecovery()
    {
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(PathName!))!;
            int count = Directory.EnumerateFiles(dir,$"{library.Current!.Id}.*.previous.dexarium").Count();
            if(File.Exists(Path.ChangeExtension(PathName,"previous.dexarium")))count++;
            Recovery = count switch { 0=>"None found", 1=>"1 local copy", _=>$"{count} local copies" };
        }
        catch (IOException) { Recovery = "Unavailable"; }
        catch (UnauthorizedAccessException) { Recovery = "Unavailable"; }
    }
    public void Inspect(Original s)
    {
        Select(s);
        Page="Analyzer";
    }
    public void Run(Action action, string message = "")
    {
        try { Status = message; action(); }
        catch (Exception e) { Status = "Could not complete · " + e.Message; }
        PropertyChanged?.Invoke(this,new(null));
    }
    public void Navigate(string page)
    {
        if(page=="Devices" && !DevicesAvailable)return;
        Page=page;
    }
    public void Open(string path, bool create)
    {
        library.Open(path,create);
        reports.Clear();
        Bank.Reset();
        history.Clear();
        Record(create?"Created archive":"Opened and verified archive");
        RefreshRecovery();
        Select(Saves.FirstOrDefault());
        Page = "Saves";
    }
    public void Close()
    {
        library.Close();
        history.Clear();
        reports.Clear();
        Bank.Reset();
        Select(null);
        Page = "Dashboard";
    }
    public void Select(Original? s)
    {
        var a = s == null ? null : Details(s);
        Pending = null;
        Selected = s;
        Report = a;
    }
    public void Import(string path,string? game=null)
    {
        Pending = null;
        FinishImport(library.Import(path,game));
    }
    public void ImportReceived(string name,byte[] data,LinkReceipt receipt)
    {
        Pending=null;
        FinishImport(library.ImportReceived(name,data,receipt));
    }
    void FinishImport(Duplicate? duplicate)
    {
        Page = "Saves";
        if (duplicate == null)
        {
            Select(Saves.Last());
            Record("Imported " + Selected!.Info.Filename);
            RefreshRecovery();
            return;
        }
        Select(Saves.Single(x => x.Info.Id == duplicate.SaveId));
        bool identical=Selected!.Info.Hash==duplicate.Hash;
        Status=identical?$"Duplicate content · SHA-256 matches {Selected.Info.Filename}.":"A save matches this trainer and generation.";
        if(identical && !Selected.Info.HasFilename(duplicate.Filename))Pending=duplicate;
    }

    public void DismissDuplicate()
    {
        library.CancelImport();
        Pending=null;
    }
    public void Associate(Guid target)
    {
        var conflict=Conflict??throw new InvalidOperationException("No pending import.");
        if(!conflict.Matches.Any(s=>s.Info.Id==target && s.Info.Hash==conflict.Incoming.Hash))
            throw new InvalidOperationException("Only identical originals can share a filename.");
        Pending=new(target,conflict.Incoming.Filename,conflict.Incoming.Hash);
        Associate();
    }
    public void Associate()
    {
        var duplicate = Pending ?? throw new InvalidOperationException("No pending filename.");
        library.Associate(duplicate);
        Record("Linked " + duplicate.Filename);
        RefreshRecovery();
        Select(Saves.Single(x => x.Info.Id == duplicate.SaveId));
    }
    public void Label(string? name)
    {
        var id = Selected!.Info.Id;
        library.Label(Selected,name);
        Record("Updated title for " + Selected.Info.Filename);
        RefreshRecovery();
        Select(Saves.Single(x => x.Info.Id == id));
    }
    public void Cleanup()
    {
        if(PathName==null)throw new InvalidOperationException("Open an archive first.");
        int count=library.Cleanup();
        RefreshRecovery();
        Status=$"Removed {count} verified legacy backups.";
    }
    public void ExportWorking(string path)
    {
        library.ExportWorking(Selected!.Info.Id,path);
        Record("Exported working save");
    }
    public void Export(string path)
    {
        library.Export(Selected!,path);
        Record("Exported " + Selected!.Info.Filename);
    }
}
