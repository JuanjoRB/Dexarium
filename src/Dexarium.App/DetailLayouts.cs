using Avalonia.Controls;
using Dexarium.Domain;
using Dexarium.Presentation;

namespace Dexarium.App;

public sealed partial class Shell
{
    string TransferValue(string key,UniversalValue value)
    {
        if(!value.Present)return "Not recorded by the earlier game";
        if(key=="Gender" && value.Value is {} gender && gender.ValueKind==System.Text.Json.JsonValueKind.Number && gender.TryGetByte(out var id))return id switch {0=>"Male",1=>"Female",2=>"Genderless",_=>UniversalText.Value(value)};
        if(key=="IsShiny" && value.Value is {} shiny && shiny.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False)
            return shiny.GetBoolean()?"Shiny":"Regular color";
        if(key is "Move1" or "Move2" or "Move3" or "Move4" && value.Value is {} json && json.ValueKind==System.Text.Json.JsonValueKind.Number && json.TryGetUInt16(out var move))
            return move==0?"No move":Bank.MoveName(move.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return UniversalText.Value(value);
    }
    Control ChangeGroups(IEnumerable<UniversalField> fields,bool includeTechnical)
    {
        var rows=TransferDetails.Rows(fields,TransferValue);
        var groups=ReadableUi.Stack();
        foreach(var group in rows.Where(r=>includeTechnical || !r.Technical).GroupBy(r=>r.Group)){
            var entries=group.ToArray();
            groups.Children.Add(ReadableUi.Fold(VisualTheme,$"{group.Key} · {entries.Length}",()=>{
                var cards=ReadableUi.Stack();
                foreach(var row in entries)cards.Children.Add(ReadableUi.Comparison(VisualTheme,row.Title,row.Before,row.After,row.Reason,row.Preservation,
                    "Before this transfer","In the destination"));
                return cards;
            }));
        }
        if(!includeTechnical && rows.Any(r=>r.Technical))groups.Children.Add(ReadableUi.Status(VisualTheme,UiTone.Information,
            "Game-specific details are also adjusted","Individual values and their explanations are in Advanced details."));
        if(rows.Length==0)groups.Children.Add(ReadableUi.Status(VisualTheme,UiTone.Information,"No field changes to list yet",
            "The complete before/after preview is available once all required choices pass validation."));
        return groups;
    }
}
