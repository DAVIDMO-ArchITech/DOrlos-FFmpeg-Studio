using System.Windows.Controls;
using FFmpegStudio.ViewModels;

namespace FFmpegStudio.Views;

public partial class FramesPage : UserControl, IDropTarget
{
    public FramesViewModel M { get; }

    public FramesPage(MainViewModel main)
    {
        M = new FramesViewModel(main);
        DataContext = M;
        InitializeComponent();
    }

    public bool HandleDrop(string[] paths) { return M.Drop(paths); }
}
