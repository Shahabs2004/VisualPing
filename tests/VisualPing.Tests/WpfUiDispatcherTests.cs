using System.Windows.Threading;
using VisualPing.Services;

namespace VisualPing.Tests;

public sealed class WpfUiDispatcherTests
{
    [Fact]
    public void InvokeWithResultWaitsForUiThread()
    {
        string? result = null;
        var thread = new Thread(() =>
        {
            var dispatcher = new WpfUiDispatcher();
            _ = Task.Run(() =>
            {
                result = dispatcher.Invoke(() => "charts");
                dispatcher.Invoke(() => Dispatcher.CurrentDispatcher.InvokeShutdown());
            });
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "The dispatcher thread did not stop.");
        Assert.Equal("charts", result);
    }
}
