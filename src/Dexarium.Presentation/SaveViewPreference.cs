namespace Dexarium.Presentation;

public enum SaveView { Atlas, List, Grid }

public sealed class SaveViewPreference(string directory)
{
    readonly string path=Path.Combine(directory,"save-view.txt");

    public SaveView Load()
    {
        try
        {
            return File.ReadAllText(path).Trim() switch
            {
                nameof(SaveView.Grid)=>SaveView.Grid,
                nameof(SaveView.List)=>SaveView.List,
                _=>SaveView.Atlas
            };
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException) {return SaveView.Atlas;}
    }

    public void Store(SaveView view)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(path,view.ToString());
    }
}
