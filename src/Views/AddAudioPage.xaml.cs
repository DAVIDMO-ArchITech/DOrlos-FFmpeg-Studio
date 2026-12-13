using System.Windows.Controls;
using FFmpegStudio.ViewModels;

namespace FFmpegStudio.Views;

public partial class AddAudioPage : UserControl, IDropTarget
{
    public AddAudioViewModel M { get; }

    public AddAudioPage(MainViewModel main)
    {
        M = new AddAudioViewModel(main);
        DataContext = M;
        InitializeComponent();
    }

    public bool HandleDrop(string[] paths) { return M.Drop(paths); }
}
