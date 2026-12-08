using Xui.Core.Abstract;

namespace Circuits;

public sealed class MainWindow : Window
{
    public MainWindow(IServiceProvider context) : base(context)
    {
        Title = "Electric Circuits";
        Content = new GameView();
    }
}
