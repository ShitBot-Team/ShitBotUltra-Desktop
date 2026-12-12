using Avalonia.Threading;

namespace shitbotteam.ultra.desktop.Services;

public sealed class AvaloniaDispatcher : IUiDispatcher
{
    public void Enqueue(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Dispatcher.UIThread.Post(action);
    }
}
