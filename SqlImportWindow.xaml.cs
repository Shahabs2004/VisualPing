using System.Data;
using System.Windows;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using VisualPing.Models;
using VisualPing.Services;
using VisualPing.ViewModels;

namespace VisualPing;

public partial class SqlImportWindow : Window
{
    private readonly MainWindowViewModel _viewModel;

    public SqlImportWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        serverBox.Text = string.IsNullOrWhiteSpace(_viewModel.SqlImportServer) ? "localhost" : _viewModel.SqlImportServer;
        databaseBox.Text = _viewModel.SqlImportDatabase ?? string.Empty;
        authCombo.SelectedIndex = _viewModel.SqlImportAuthMode is 0 or 1 ? _viewModel.SqlImportAuthMode : 0;
        trustCertBox.IsChecked = _viewModel.SqlImportTrustServerCertificate;
        userBox.Text = _viewModel.SqlImportUserName ?? string.Empty;
        passwordBox.Password = _viewModel.SqlImportPassword ?? string.Empty;
        queryBox.Text = string.IsNullOrWhiteSpace(_viewModel.SqlImportQuery) ? DefaultQuery : _viewModel.SqlImportQuery;
        UpdateAuthFields();
        authCombo.SelectionChanged += (_, _) => UpdateAuthFields();
    }

    private static string DefaultQuery =>
@"-- Visual Ping SQL import template.
-- Required column: Address (or Target)
-- Optional columns: Name, Probe, Port, Url, DnsServer
-- Probe values: ping, tcp, https, dns, jitter
SELECT
    '127.0.0.1' AS Address,
    'Loopback'   AS Name,
    'ping'       AS Probe,
    0            AS Port,
    ''           AS Url,
    ''           AS DnsServer
UNION ALL
SELECT 'example.com', 'Example site', 'https', 0, 'https://example.com/', ''
UNION ALL
SELECT '8.8.8.8', 'Google DNS', 'dns', 0, '', '8.8.8.8';";

    private void UpdateAuthFields()
    {
        var sqlAuth = authCombo.SelectedIndex == 1;
        userBox.IsEnabled = sqlAuth;
        passwordBox.IsEnabled = sqlAuth;
    }

    private string BuildConnectionString()
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = serverBox.Text.Trim(),
            InitialCatalog = databaseBox.Text.Trim(),
            TrustServerCertificate = trustCertBox.IsChecked == true,
            ConnectTimeout = 15,
        };

        if (authCombo.SelectedIndex == 1)
        {
            builder.UserID = userBox.Text.Trim();
            builder.Password = passwordBox.Password;
            builder.IntegratedSecurity = false;
        }
        else
        {
            builder.IntegratedSecurity = true;
        }

        return builder.ConnectionString;
    }

    private void SyncToViewModel()
    {
        _viewModel.SqlImportServer = serverBox.Text.Trim();
        _viewModel.SqlImportDatabase = databaseBox.Text.Trim();
        _viewModel.SqlImportAuthMode = authCombo.SelectedIndex;
        _viewModel.SqlImportTrustServerCertificate = trustCertBox.IsChecked == true;
        _viewModel.SqlImportUserName = userBox.Text.Trim();
        _viewModel.SqlImportPassword = passwordBox.Password;
        _viewModel.SqlImportQuery = queryBox.Text;
    }

    private async void TestConnection_Click(object sender, RoutedEventArgs e)
    {
        SyncToViewModel();
        await _viewModel.SaveSqlImportSettingsAsync();
        statusText.Text = "Testing connection...";
        statusText.Foreground = System.Windows.Media.Brushes.Gray;

        try
        {
            await using var connection = new SqlConnection(BuildConnectionString());
            await connection.OpenAsync();
            statusText.Text = "Connection successful.";
            statusText.Foreground = System.Windows.Media.Brushes.Green;
        }
        catch (Exception ex)
        {
            statusText.Text = $"Connection failed: {ex.Message}";
            statusText.Foreground = System.Windows.Media.Brushes.Red;
        }
    }

    private async void FetchPreview_Click(object sender, RoutedEventArgs e)
    {
        SyncToViewModel();
        await _viewModel.SaveSqlImportSettingsAsync();
        statusText.Text = "Fetching data...";
        statusText.Foreground = System.Windows.Media.Brushes.Gray;

        try
        {
            var table = await FetchDataAsync();
            previewGrid.ItemsSource = table.DefaultView;
            statusText.Text = $"Fetched {table.Rows.Count} row(s).";
            statusText.Foreground = System.Windows.Media.Brushes.Green;
        }
        catch (Exception ex)
        {
            statusText.Text = $"Fetch failed: {ex.Message}";
            statusText.Foreground = System.Windows.Media.Brushes.Red;
        }
    }

    private async Task<DataTable> FetchDataAsync()
    {
        var table = new DataTable();
        await using var connection = new SqlConnection(BuildConnectionString());
        await connection.OpenAsync();
        await using var command = new SqlCommand(queryBox.Text, connection)
        {
            CommandTimeout = 60,
        };
        await using var reader = await command.ExecuteReaderAsync();
        table.Load(reader);
        return table;
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        statusText.Text = "Importing...";
        statusText.Foreground = System.Windows.Media.Brushes.Gray;

        try
        {
            SyncToViewModel();
            await _viewModel.SaveSqlImportSettingsAsync();
            var table = await FetchDataAsync();
            var added = 0;
            var skipped = 0;

            foreach (DataRow row in table.Rows)
            {
                var address = GetColumnValue(row, table, "Address", "Target");
                if (string.IsNullOrWhiteSpace(address))
                {
                    skipped++;
                    continue;
                }

                var name = GetColumnValue(row, table, "Name") ?? string.Empty;
                var probeText = GetColumnValue(row, table, "Probe") ?? string.Empty;
                var portText = GetColumnValue(row, table, "Port") ?? string.Empty;
                var url = GetColumnValue(row, table, "Url") ?? string.Empty;
                var dnsServer = GetColumnValue(row, table, "DnsServer") ?? string.Empty;

                var kind = ParseProbeKind(probeText, _viewModel.SelectedProbe);
                int port = 0;
                if (!string.IsNullOrWhiteSpace(portText))
                    int.TryParse(portText, out port);

                try
                {
                    var monitor = new ProbeMonitorService(
                        new ProbeHistory(_viewModel.HistoryCapacity is >= 100 and <= 50000 ? _viewModel.HistoryCapacity : 50000),
                        _viewModel.Transport,
                        _viewModel.LoggerFactory.CreateLogger<ProbeMonitorService>());

                    var chart = new ProbeChart(monitor, string.Empty)
                    {
                        IsRemovable = true,
                    };

                    chart.Name = name;
                    chart.SelectedProbe = kind;

                    switch (kind)
                    {
                        case ProbeKind.Ping:
                            chart.Address = address;
                            break;
                        case ProbeKind.Tcp:
                            chart.TcpHost = address;
                            chart.TcpPort = port > 0 ? port : 80;
                            break;
                        case ProbeKind.Https:
                            chart.HttpsUrl = string.IsNullOrWhiteSpace(url) ? address : url;
                            break;
                        case ProbeKind.Dns:
                            chart.DnsHost = address;
                            chart.DnsServer = dnsServer;
                            break;
                        case ProbeKind.Jitter:
                            chart.JitterHost = address;
                            chart.JitterPort = port > 0 ? port : 5060;
                            break;
                    }

                    monitor.UpdateTiming(_viewModel.TimeoutMilliseconds, _viewModel.IntervalMilliseconds);
                    _viewModel.WireChartPublic(chart);
                    _viewModel.Charts.Add(chart);
                    added++;
                }
                catch
                {
                    skipped++;
                }
            }

            foreach (var chart in _viewModel.Charts.TakeLast(added))
            {
                await _viewModel.StartChartAsync(chart);
            }

            statusText.Text = added > 0
                ? $"Imported {added} chart(s). {skipped} row(s) skipped."
                : $"No charts imported. {skipped} row(s) skipped.";
            statusText.Foreground = added > 0
                ? System.Windows.Media.Brushes.Green
                : System.Windows.Media.Brushes.Red;
        }
        catch (Exception ex)
        {
            statusText.Text = $"Import failed: {ex.Message}";
            statusText.Foreground = System.Windows.Media.Brushes.Red;
        }
    }

    private static string? GetColumnValue(DataRow row, DataTable table, params string[] names)
    {
        foreach (var name in names)
        {
            foreach (DataColumn col in table.Columns)
            {
                if (string.Equals(col.ColumnName, name, StringComparison.OrdinalIgnoreCase))
                {
                    var value = row[col];
                    if (value is null || value == DBNull.Value)
                        return null;
                    return Convert.ToString(value)?.Trim();
                }
            }
        }
        return null;
    }

    private static ProbeKind ParseProbeKind(string text, ProbeKind defaultKind)
    {
        if (string.IsNullOrWhiteSpace(text))
            return defaultKind;

        return text.Trim().ToLowerInvariant() switch
        {
            "ping" => ProbeKind.Ping,
            "tcp" => ProbeKind.Tcp,
            "https" or "http" => ProbeKind.Https,
            "dns" => ProbeKind.Dns,
            "jitter" => ProbeKind.Jitter,
            _ => defaultKind,
        };
    }

    private async void Close_Click(object sender, RoutedEventArgs e)
    {
        SyncToViewModel();
        await _viewModel.SaveSqlImportSettingsAsync();
        Close();
    }
}
