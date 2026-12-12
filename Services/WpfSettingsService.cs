using System.IO;
using System.Text;
using Microsoft.Win32;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using VisualPing.Models;

namespace VisualPing.Services;

public sealed class WpfSettingsService : ISettingsService
{
    public async Task<bool> SaveAsync(PingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var dialog = new SaveFileDialog
        {
            Filter = "XML settings (*.xml)|*.xml",
            DefaultExt = "xml",
            FileName = "VisualPing-settings.xml"
        };

        if (dialog.ShowDialog() != true)
            return false;

        await File.WriteAllTextAsync(dialog.FileName, SettingsXml.Serialize(settings), Encoding.UTF8);
        return true;
    }

    public async Task<PingSettings?> LoadAsync()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "XML settings (*.xml)|*.xml"
        };

        if (dialog.ShowDialog() != true)
            return null;

        await using var stream = File.OpenRead(dialog.FileName);

        if (stream.Length > SettingsXml.MaximumSettingsFileBytes)
            throw new InvalidDataException("The settings file is too large.");

        using var reader = new StreamReader(stream);
        return SettingsXml.Deserialize(await reader.ReadToEndAsync());
    }
}
