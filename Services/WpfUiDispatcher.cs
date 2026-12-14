using System.Windows.Threading;

namespace VisualPing.Services;

public sealed class WpfUiDispatcher : IUiDispatcher
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    public void Invoke(Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);

        if (_dispatcher.CheckAccess())
            callback();
        else
            _ = _dispatcher.BeginInvoke(callback);
    }

    public T Invoke<T>(Func<T> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);

        return _dispatcher.CheckAccess() ? callback() : _dispatcher.Invoke(callback);
    }
}
