using Avalonia.Controls;

namespace Dexarium.App;

// Workflow inputs stay in their tabs; connection and pending imports stay shared.
public sealed class DeviceTabs : TabControl
{
    // Avalonia looks up control themes by type. Reuse TabControl's template;
    // this subclass has no separate theme and otherwise renders nothing.
    protected override Type StyleKeyOverride=>typeof(TabControl);

    public DeviceTabs(Control send,Control receive,int selected,Action<int> selectedChanged)
    {
        StackPanel[] pages=[new(){Spacing=16,Children={send}},new(){Spacing=16,Children={receive}}];
        ItemsSource=new[]{new TabItem{Header="Send",Content=pages[0]},new TabItem{Header="Receive",Content=pages[1]}};
        SelectedIndex=selected is 0 or 1?selected:0;
        SelectionChanged+=(_,e)=>{
            if(!ReferenceEquals(e.Source,this) || SelectedIndex is not (0 or 1))return;
            selectedChanged(SelectedIndex);
        };
    }

    public static StackPanel SharedLayout(Control attention,Control connection,DeviceTabs tabs)=>
        new(){Spacing=16,Children={attention,connection,tabs}};
}
