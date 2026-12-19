using Dexarium.Domain;

namespace Dexarium.Presentation;

public static class LegalityText
{
    public const string Note="* Passed PKHeX checks with an unusual detail. No correction required.";
    public static string Label(this LegalityStatus status)=>status switch {
        LegalityStatus.Legal=>"Valid",LegalityStatus.Fishy=>"Valid*",
        LegalityStatus.Illegal=>"Illegal",_=>"Unavailable"
    };

    public static string Explanation(this LegalityIssue issue)
    {
        if(issue.Status!=LegalityStatus.Fishy)return issue.Message;
        if(issue.Detail!=null)return issue.Detail;
        const string prefix="Fishy: ";
        return issue.Message.StartsWith(prefix,StringComparison.Ordinal)?issue.Message[prefix.Length..]:issue.Message;
    }

    public static string Summary(this LegalityResult result)=>
        result.Issues.FirstOrDefault()?.Explanation()??"No issues found";

    // Render old and new audit entries consistently without rewriting archived text.
    public static string HistoryLabel(string text)
    {
        var parts=text.Split(" · ",2);
        var pair=parts[0].Split(" → ");
        if(pair.Length!=2 || !Enum.TryParse<LegalityStatus>(pair[0],out var from)
            || !Enum.TryParse<LegalityStatus>(pair[1],out var to))return text;
        parts[0]=$"{from.Label()} → {to.Label()}";
        return string.Join(" · ",parts);
    }
}
