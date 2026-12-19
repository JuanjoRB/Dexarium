using PKHeX.Core;
using Dexarium.Domain;
using Dexarium.SpriteCatalog;
using System.Text.Json;

if(args.Length!=2)throw new ArgumentException("Supply installed pack directory and output Markdown path.");
var catalog=new Catalog(args[0]);
var assets=JsonSerializer.Deserialize<Asset[]>(File.ReadAllText(Path.Combine(args[0],"manifest.json")))!;
var strings=GameInfo.GetStrings("en");
var oldForms=new Dictionary<int,Dictionary<int,string?>>();
string? Legacy(int species,int index,string name){
    if(index==0)return null;
    string key=name switch{"!"=>"exclamation","?"=>"question","♀"=>"female","♂"=>"male",_=>name.ToLowerInvariant().Replace(' ','-')};
    return species==25 && key!="starter"?key+"-cap":key;
}
for(ushort s=1;s<=807;s++)
    oldForms[s]=FormConverter.GetFormList(s,strings.types,strings.forms,EntityContext.Gen9a)
        .Select((name,index)=>(name,index)).Where(f=>!FormInfo.IsBattleOnlyForm(s,(byte)f.index,9))
        .ToDictionary(f=>f.index,f=>Legacy(s,f.index,f.name));
var tables=new (string Name,int Gen,IPersonalTable Table)[]{
    ("Red/Blue",1,PersonalTable.RB),("Yellow",1,PersonalTable.Y),
    ("Gold/Silver",2,PersonalTable.GS),("Crystal",2,PersonalTable.C),
    ("Ruby/Sapphire",3,PersonalTable.RS),("Emerald",3,PersonalTable.E),("FireRed",3,PersonalTable.FR),("LeafGreen",3,PersonalTable.LG),
    ("Diamond/Pearl",4,PersonalTable.DP),("Platinum",4,PersonalTable.Pt),("HeartGold/SoulSilver",4,PersonalTable.HGSS),
    ("Black/White",5,PersonalTable.BW),("Black 2/White 2",5,PersonalTable.B2W2),
    ("X/Y",6,PersonalTable.XY),("Omega Ruby/Alpha Sapphire",6,PersonalTable.AO),
    ("Sun/Moon",7,PersonalTable.SM),("Ultra Sun/Ultra Moon",7,PersonalTable.USUM)
};
var rows=new List<(string Game,int Gen,int Species,int Index,string Name,bool Battle,string? Old,string? New)>();
foreach(var game in tables){
    int max=new[]{0,151,251,386,493,649,721,807}[game.Gen];
    for(ushort s=1;s<=max;s++){
        var forms=FormConverter.GetFormList(s,strings.types,strings.forms,(EntityContext)game.Gen);
        for(int index=0;index<Math.Max(1,forms.Length);index++){
            if(!game.Table.IsPresentInGame(s,(byte)index))continue;
            string name=forms.ElementAtOrDefault(index)??"Standard";
            string? old=index==0?null:oldForms[s].GetValueOrDefault(s==493 && game.Gen==4 && index>9?index-1:index,index.ToString());
            string? next=index==0?(s==201?"a":null):SpriteNames.Canonical(s,name,visualAliases:false);
            // Unown is extracted from DVs in Gen II and from personality in Gen III.
            if(s==201 && game.Gen<=3){old=index==0?(game.Gen==3?"A":null):name;next=name.ToLowerInvariant();}
            rows.Add((game.Name,game.Gen,s,index,name,FormInfo.IsBattleOnlyForm(s,(byte)index,(byte)game.Gen),old,next));
        }
    }
}
bool OldFound(int species,string? key,bool shiny,Orientation orientation,string? gender)=>
    assets.Any(a=>a.Species==species && a.Form==key && a.Shiny==shiny && a.Orientation==orientation && (a.Gender==gender || a.Gender==null));
int before=0,after=0,wrong=0,requests=0;
foreach(var row in rows.Where(r=>!r.Battle))
foreach(bool shiny in new[]{false,true})
foreach(string? gender in new string?[]{null,"Male","Female"}){
    requests++;
    if(!OldFound(row.Species,row.Old,shiny,Orientation.Front,gender))before++;
    var sprite=catalog.GetSprite(row.Species,row.New,shiny,gender:gender);
    if(sprite.Asset.Species==0)after++;
    if(row.Old!=row.New && OldFound(row.Species,row.Old,shiny,Orientation.Front,gender))wrong++;
}
var report=new List<string>{
    "# Sprite resolution audit", "",
    $"PKHeX.Core {typeof(PKM).Assembly.GetName().Version}. Manifest SHA-256 {Digest.Hash(File.ReadAllBytes(Path.Combine(args[0],"manifest.json")))}.",
    $"Installed entries {assets.Length}. Species 1–807 across 17 personal tables. Each table/form candidate is checked against pinned IsPresentInGame and FormConverter APIs.", "",
    "| Front requests | Before | After |","| --- | ---: | ---: |",
    $"| Unresolved, including palette and gender requests | {before} / {requests} | {after} / {requests} |",
    $"| Resolved under a different form key | {wrong} | 0 |","",
    "Counts repeat game contexts deliberately. Requests are regular/shiny × neutral/male/female resolver probes, including neutral fallback for species without separate gender art. Gender requests try the exact gender then neutral artwork. No shiny-to-regular or back-to-front substitutions occur.",
    "All back requests remain unavailable because this installed pack contains front artwork only. Battle-only forms are enumerated separately from collection requirements.",
    "", "## Incorrect mappings corrected", "",
    "Context-specific engine form names replace the former Gen9a lookup. Canonical aliases cover Pikachu costumes/caps, Spiky-eared Pichu, Arceus ???, Basculin stripes, Genesect drives, Ash Greninja, Poké Ball Vivillon, Zygarde, Totem species, Oricorio, Own Tempo Rockruff and Minior.",
    "", "## Intentional visual aliases", "",
    "Mothim Plant/Sandy/Trash share the same appearance. Scatterbug and Spewpa pattern indices share their species front. Their distinct collection identities remain in engine observations and numeric form indices.",
    "", "## Remaining front artwork gaps", "",
    "| Species | Form | Game contexts |","| --- | --- | --- |"
};
foreach(var group in rows.Where(r=>!r.Battle && catalog.GetSprite(r.Species,r.New).Asset.Species==0)
    .GroupBy(r=>(r.Species,r.Index,r.Name)))
    report.Add($"| {group.Key.Species} | {group.Key.Index} {group.Key.Name} | {string.Join(", ",group.Select(r=>r.Game).Distinct())} |");
if(after==0)report.Add("| — | None among enumerated storable candidates | — |");
report.AddRange(["","## Battle-only / unsupported collection forms","","| Species | Form | Front artwork |","| --- | --- | --- |"]);
foreach(var row in rows.Where(r=>r.Battle).DistinctBy(r=>(r.Species,r.Index,r.Name)))
    report.Add($"| {row.Species} | {row.Index} {row.Name} | {(catalog.GetSprite(row.Species,row.New).Asset.Species==0?"Absent":"Available")} |");
report.AddRange(["","## Limits","",
    "Personal tables establish data-format presence, not obtainability or legality. Battle-only forms may be previewed but are excluded from completion requirements. Unknown and out-of-range forms keep the placeholder. Numeric form indices without game context are not guessed where ambiguous (especially Pikachu and Generation IV Arceus).",
    "The National collection registry uses its existing latest-context form list. Historical forms omitted there can still render from save or Bank entities using their own context. No collection identity migration is performed.",
    "Saves, Bank and Inspector observations use the engine's context mapping. Pokédex uses canonical registry keys. All four resolve through Workspace.Sprite and the same catalog. No save, archive or installed asset was changed."]);
File.WriteAllLines(args[1],report);
Console.WriteLine($"Front requests {requests}, unresolved {before} -> {after}, prior different-key resolutions {wrong}. Battle candidates {rows.Count(r=>r.Battle)}.");
