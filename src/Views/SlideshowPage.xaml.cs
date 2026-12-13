using System.Windows.Controls;
using FFmpegStudio.ViewModels;

namespace FFmpegStudio.Views;

public partial class SlideshowPage : UserControl, IDropTarget
{
    public SlideshowViewModel M { get; }

    public SlideshowPage(MainViewModel main)
    {
        M = new SlideshowViewModel(main);
        DataContext = M;
        InitializeComponent();
    }

    public bool HandleDrop(string[] paths) { return M.Drop(paths); }
}
