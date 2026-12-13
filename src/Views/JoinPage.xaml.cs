using System.Windows.Controls;
using FFmpegStudio.ViewModels;

namespace FFmpegStudio.Views;

public partial class JoinPage : UserControl, IDropTarget
{
    public JoinViewModel M { get; }

    public JoinPage(MainViewModel main)
    {
        M = new JoinViewModel(main);
        DataContext = M;
        InitializeComponent();
    }

    public bool HandleDrop(string[] paths) { M.Add(paths); return M.HasItems; }
}
