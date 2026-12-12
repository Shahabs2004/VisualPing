using System.Windows;
using Application = System.Windows.Application;

namespace VisualPing.Services;

public sealed class WpfApplicationService : IApplicationService
{
    public void Shutdown() => Application.Current.Shutdown();
}
