using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using WallpaperEngine.Models.WallpaperSources;
using WallpaperEngine.Services.WallpaperSources;
using WallpaperEngine.Services.WallpaperSources.Sources;
using WallpaperEngine.ViewModels;

namespace WallpaperEngine.Views;

public partial class WallpaperBrowserWindow : Window
{
    private readonly MainWindowViewModel? _main;
    private WallpaperBrowserViewModel? _browser;
    private CancellationTokenSource? _operation;
    private TaskCompletionSource? _operationDone;
    private WallpaperItem? _selected;
    private string? _downloadedPath;
    private bool _closed;
    private bool _busy;

    public WallpaperBrowserWindow()
    {
        InitializeComponent();
    }

    public WallpaperBrowserWindow(MainWindowViewModel main) : this()
    {
        _main = main;
        var http = new WallpaperHttpClient();
        var sources = new IWallpaperSource[] { new MoeWallsSource(http), new MotionBgsSource(http) };
        _browser = new WallpaperBrowserViewModel(http, new WallpaperSourceManager(sources));
        ResultsList.ItemsSource = _browser.Cards;
        SourceBox.ItemsSource = new[] { "Minden forrás" }.Concat(sources.Select(x => x.Name)).ToArray();
        SourceBox.SelectedIndex = 0;
        FolderText.Text = main.Settings.FolderPath;
        Closed += (_, _) =>
        {
            _closed = true;
            _operation?.Cancel();
            if (!_busy) _browser?.Dispose();
        };
        Activated += (_, _) =>
        {
            FolderText.Text = main.Settings.FolderPath;
            UpdateControls();
        };
    }

    public async Task CloseAndDrainAsync()
    {
        var task = _operationDone?.Task;
        Close();
        if (task != null) await task;
    }

    private async void QueryBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_busy) { e.Handled = true; await SearchAsync(true); }
    }
    private async void Search_Click(object? sender, RoutedEventArgs e) => await SearchAsync(true);
    private async void More_Click(object? sender, RoutedEventArgs e) => await SearchAsync(false);
    private void Cancel_Click(object? sender, RoutedEventArgs e) => _operation?.Cancel();

    private Task SearchAsync(bool reset) => RunAsync(async ct =>
    {
        var browser = _browser!;
        if (reset)
        {
            ResultsList.SelectedItem = null;
            var index = SourceBox.SelectedIndex - 1;
            var sourceId = index >= 0 && index < browser.Sources.Count ? browser.Sources[index].Id : null;
            browser.Reset((QueryBox.Text ?? "").Trim(), sourceId);
        }
        StatusText.Text = "Találatok lekérése…";
        var status = await browser.LoadMoreAsync(ct);
        if (!_closed) StatusText.Text = status;
    });

    private void Results_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        _selected = (ResultsList.SelectedItem as WallpaperCard)?.Item;
        _downloadedPath = null;
        QualityBox.ItemsSource = null;
        SelectedTitle.Text = _selected?.Title ?? "Válassz egy hátteret";
        SelectedSource.Text = _selected == null ? "" : $"{_selected.SourceName} • {_selected.Resolution ?? "Videó"}";
        DownloadText.Text = "";
        DownloadProgressBar.IsVisible = false;
        UpdateControls();
    }

    private void Quality_SelectionChanged(object? sender, SelectionChangedEventArgs e) => UpdateControls();

    private async void Options_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is not { } item) return;
        await RunAsync(async ct =>
        {
            DownloadText.Text = "Letöltési linkek lekérése…";
            QualityBox.ItemsSource = null;
            var options = await _browser!.GetOptionsAsync(item, ct);
            ct.ThrowIfCancellationRequested();
            QualityBox.ItemsSource = options;
            QualityBox.SelectedIndex = options.Count > 0 ? 0 : -1;
            DownloadText.Text = options.Count > 0 ? "Válassz minőséget, majd töltsd le."
                : "Nem található letöltési link. Nyisd meg az eredeti oldalt.";
        }, detail: true);
    }

    private async void Download_Click(object? sender, RoutedEventArgs e)
    {
        if (_main == null || _selected is not { } item ||
            QualityBox.SelectedItem is not WallpaperDownloadOption option) return;
        var folder = _main.Settings.FolderPath;
        await RunAsync(async ct =>
        {
            _downloadedPath = null;
            DownloadProgressBar.IsVisible = true;
            DownloadProgressBar.IsIndeterminate = true;
            DownloadProgressBar.Value = 0;
            DownloadText.Text = "Letöltés…";
            var progress = new Progress<DownloadProgress>(p =>
            {
                if (_closed || !_busy || ct.IsCancellationRequested || _downloadedPath != null) return;
                DownloadProgressBar.IsIndeterminate = p.Percent == null;
                if (p.Percent is { } percent) DownloadProgressBar.Value = percent;
                DownloadText.Text = $"{p.BytesReceived / 1048576d:F1} MB" +
                    (p.TotalBytes is { } total ? $" / {total / 1048576d:F1} MB" : "");
            });
            var path = await _browser!.DownloadAsync(item, option, folder, progress, ct);
            if (_closed) return;
            _downloadedPath = path;
            DownloadProgressBar.IsIndeterminate = false;
            DownloadProgressBar.Value = 100;
            DownloadText.Text = $"Letöltve: {Path.GetFileName(path)}";
            if (_main.IsInMediaFolder(path)) _main.RefreshMediaLibrary();
            else DownloadText.Text += "\nA célmappa időközben megváltozott.";
        }, detail: true);
    }

    private void Apply_Click(object? sender, RoutedEventArgs e)
    {
        if (_downloadedPath == null || _main == null) return;
        DownloadText.Text = _main.ShowDownloadedWallpaper(_downloadedPath)
            ? "Beállítva. A szokásos diavetítés tovább működik."
            : "Nem állítható be most. Ellenőrizd a médiamappát, vagy próbáld újra.";
        UpdateControls();
    }

    private void Original_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected == null || _selected.PageUri.Scheme != Uri.UriSchemeHttps) return;
        try { Process.Start(new ProcessStartInfo(_selected.PageUri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { DownloadText.Text = ex.Message; }
    }

    private async Task RunAsync(Func<CancellationToken, Task> action, bool detail = false)
    {
        if (_browser == null || _busy || _closed) return;
        _busy = true;
        using var cts = new CancellationTokenSource();
        _operation = cts;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _operationDone = done;
        UpdateControls();
        try { await action(cts.Token); }
        catch (OperationCanceledException)
        {
            if (!_closed)
            {
                var message = cts.IsCancellationRequested ? "Megszakítva." : "A kérés időtúllépés miatt megszakadt.";
                if (detail) DownloadText.Text = message; else StatusText.Text = message;
            }
        }
        catch (Exception ex)
        {
            if (!_closed)
            {
                if (detail) DownloadText.Text = ex.Message + "\nAz eredeti oldal továbbra is megnyitható.";
                else StatusText.Text = ex.Message;
            }
        }
        finally
        {
            _operation = null;
            _operationDone = null;
            _busy = false;
            if (_closed) _browser.Dispose();
            else
            {
                DownloadProgressBar.IsIndeterminate = false;
                UpdateControls();
            }
            done.TrySetResult();
        }
    }

    private void UpdateControls()
    {
        if (_browser == null || _closed) return;
        SearchButton.IsEnabled = !_busy;
        QueryBox.IsEnabled = !_busy;
        SourceBox.IsEnabled = !_busy;
        ResultsList.IsEnabled = !_busy;
        MoreButton.IsEnabled = !_busy && _browser.CanLoadMore;
        CancelButton.IsEnabled = _busy;
        OriginalButton.IsEnabled = !_busy && _selected != null;
        OptionsButton.IsEnabled = !_busy && _selected != null;
        QualityBox.IsEnabled = !_busy && QualityBox.ItemsSource != null;
        DownloadButton.IsEnabled = !_busy && _selected != null && QualityBox.SelectedItem is WallpaperDownloadOption;
        ApplyButton.IsEnabled = !_busy && _downloadedPath != null && _main?.IsInMediaFolder(_downloadedPath) == true;
    }
}
