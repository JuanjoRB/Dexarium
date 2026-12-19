using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Dexarium.Completion;

namespace Dexarium.App;

sealed record FormTreeNode(string Name,FormCollectionItem? Item,FormTreeNode[] Children);

public sealed partial class Shell
{
    int collectionMode;
    bool bankOnly;
    int dexGeneration;
    Ownership dexOwnership;
    string dexQuery="";
    (Guid? BankId,Dexarium.Domain.SourceSlot? Source) locating;

    ComboBox DexPicker()
    {
        string[] modes=["National Living Dex","Shiny Living Dex","Form collection","Game Pokédex"];
        if(vm.Selected==null && collectionMode==3)collectionMode=0;
        var picker=Options("Pokédex view",vm.Selected==null?modes[..3]:modes,collectionMode);
        picker.SelectionChanged+=(_,_)=>{
            if(picker.SelectedIndex<0 || picker.SelectedIndex==collectionMode)return;
            collectionMode=picker.SelectedIndex;
            vm.Run(()=>{});
        };
        return picker;
    }

    void Locate(Specimen specimen)
    {
        locating=(specimen.BankId,specimen.Source);
        try { vm.Run(()=>vm.Locate(specimen)); }
        finally { locating=default; }
    }

    Control CollectionDex()
    {
        var modePicker=DexPicker();
        var mode=(DexMode)collectionMode;
        bool shiny=mode==DexMode.Shiny;
        var dex=vm.CollectionDex(mode,bankOnly);
        var progress=dex.Progress;
        var meters=new ContentControl {HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var scope=Options("Collection source",["Bank + active saves","Bank only"],bankOnly?1:0);
        scope.SelectionChanged+=(_,_)=>{
            if(scope.SelectedIndex<0)return;
            bankOnly=scope.SelectedIndex==1;
            vm.Run(()=>{});
        };
        var generations=Options("Generation",new[]{"All generations"}
            .Concat(progress.Select(g=>$"Gen {g.Generation} · {g.Owned}/{g.Total}")).ToArray(),
            Array.FindIndex(progress,g=>g.Generation==dexGeneration)+1);
        var filter=Options("Progress filter",["All","Collected","Missing","Registered","Living Dex","Unregistered"],(int)dexOwnership);
        var summary=Txt("",14,P.Soft);
        var inspector=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};

        Control SpriteFor(LivingEntry e,int size,string? gender=null)=>
            SpriteImage(e.Species.Number,e.Name,e.Form?.SpriteKey,shiny,size,gender);
        var list=new ListBox {
            Background=Ink(P.Ground),BorderThickness=new Thickness(0),Padding=new Thickness(0),
            ItemTemplate=new FuncDataTemplate<LivingEntry>((e,_)=>{
                // Avalonia clears the item while recycling an off-screen row.
                if(e is null)return new Border();
                var name=Txt(e.Name,14,bold:true);
                name.TextWrapping=TextWrapping.NoWrap;
                name.TextTrimming=TextTrimming.CharacterEllipsis;
                var row=Columns("44,60,*",Caption(e.Species.Number.ToString("D3")),SpriteFor(e,52),
                    Stack(3,name,Medal(e.State)));
                ToolTip.SetTip(row,e.Name);
                AutomationProperties.SetName(row,$"{e.Name}, {Award(e.State)}");
                return row;
            })
        };
        AutomationProperties.SetName(list,"Collection entries");
        var formTree=new TreeView {
            Background=Ink(P.Ground),BorderThickness=new Thickness(0),Padding=new Thickness(0),
            ItemTemplate=new FuncTreeDataTemplate<FormTreeNode>((node,_)=>{
                if(node.Item is not {} item)
                    return Txt(node.Name,14,bold:true);
                var name=Txt(item.Name,14,bold:true);
                name.TextWrapping=TextWrapping.NoWrap;
                name.TextTrimming=TextTrimming.CharacterEllipsis;
                var row=Columns("44,60,*",Caption(item.Entry.Species.Number.ToString("D3")),
                    SpriteFor(item.Entry,52,item.Gender),Stack(3,name,Medal(item.State)));
                ToolTip.SetTip(row,item.Name);
                AutomationProperties.SetName(row,$"{item.Name}, {Award(item.State)}");
                return row;
            },node=>node.Children)
        };
        AutomationProperties.SetName(formTree,"Form collection species and forms");
        void Show(LivingEntry entry,string? gender=null,Specimen[]? copies=null)
        {
            inspector.Content=Scroll(SpeciesDetails(copies is null?entry:entry with {Copies=copies},
                mode,bankOnly,gender:gender));
        }
        list.SelectionChanged+=(_,_)=>{if(list.SelectedItem is LivingEntry entry)Show(entry);};
        formTree.SelectionChanged+=(_,_)=>{
            if(formTree.SelectedItem is FormTreeNode {Item:{} item})Show(item.Entry,item.Gender,item.Copies);
            else inspector.Content=Box(Txt("Expand a species and select a form."),12,P.Surface);
        };
        Control entryList=mode==DexMode.Forms?formTree:list;
        void Refresh()
        {
            if(generations.SelectedIndex<0 || filter.SelectedIndex<0)return;
            dexGeneration=generations.SelectedIndex==0?0:progress[generations.SelectedIndex-1].Generation;
            dexOwnership=(Ownership)filter.SelectedIndex;
            var group=progress.FirstOrDefault(p=>p.Generation==dexGeneration)??dex.Overall;
            meters.Content=ProgressStrip(group,mode);
            if(mode==DexMode.Forms)
            {
                var groups=dex.FilterForms(dexGeneration,dexOwnership,dexQuery);
                var nodes=groups.Select(g=>new FormTreeNode(
                    $"{g.Species.Name} · {g.Items.Select(i=>i.Entry.Form!.Index).Distinct().Count()} forms",null,g.Items.Select(item=>
                    new FormTreeNode(item.Name,item,[])).ToArray())).ToArray();
                int shown=groups.Sum(g=>g.Items.Select(i=>i.Entry.Form!.Index).Distinct().Count());
                formTree.ItemsSource=nodes;
                summary.Text=$"{group.Total-group.Owned:N0} missing   ·   {shown:N0} eligible forms shown";
                if(shown==0)inspector.Content=Box(Txt("No matches for these filters."),12,P.Surface);
                else inspector.Content=Box(Txt("Expand a species and select a form."),12,P.Surface);
            }
            else
            {
                var rows=dex.Filter(dexGeneration,dexOwnership,dexQuery);
                list.ItemsSource=rows;
                summary.Text=$"{group.Total-group.Owned:N0} missing   ·   {rows.Length:N0} shown";
                if(rows.Length==0)inspector.Content=Box(Txt("No matches for these filters."),12,P.Surface);
                else {list.SelectedIndex=0;list.ScrollIntoView(0);}
            }
        }
        var searchBar=Search("Search name or number",text=>{dexQuery=text;Refresh();});
        searchBar.Text=dexQuery;
        generations.SelectionChanged+=(_,_)=>Refresh();
        filter.SelectionChanged+=(_,_)=>Refresh();
        Refresh();
        var top=Stack(8,Columns("*,8,*,8,*",modePicker,new Border(),scope,new Border(),generations),
            meters,Columns("*,8,152,12,Auto",searchBar,new Border(),filter,new Border(),summary),Rule(),new Border());
        return Above(top,Columns("1.25*,12,*",entryList,new Border(),inspector));
    }
}
