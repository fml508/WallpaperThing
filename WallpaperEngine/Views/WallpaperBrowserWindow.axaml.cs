using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Interactivity;
using WallpaperEngine.Models.WallpaperSources;
using WallpaperEngine.Services.WallpaperSources;
using WallpaperEngine.ViewModels;
using WallpaperEngine.Services.Panels;

namespace WallpaperEngine.Views;

public partial class WallpaperBrowserWindow : Window
{
    private readonly PanelClient? _main;
    private WallpaperBrowserViewModel? _browser;
    private CancellationTokenSource? _operation;
    private TaskCompletionSource? _operationDone;
    private WallpaperItem? _selected;
    private string? _downloadedPath;
    private bool _closed;
    private bool _busy;
    private SourcePreferences? _sourcePreferences;
    private DispatcherTimer? _previewTimer;

    public WallpaperBrowserWindow()
    {
        InitializeComponent();
    }

    // Window dimensions are logical units, screen work areas include pixel offsets.
    // Leave room for non-client borders, caption and taskbars on any monitor.
    internal static (double W, double H) FitBrowser(PixelRect work, double scale)
    {
        if (scale <= 0 || !double.IsFinite(scale)) scale = 1;
        return (Math.Clamp(Math.Floor(work.Width / scale) - 48, 1, 1120),
                Math.Clamp(Math.Floor(work.Height / scale) - 80, 1, 750));
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen == null || WindowState != Avalonia.Controls.WindowState.Normal) return;
        var area = screen.WorkingArea;
        if (area.Width <= 0 || area.Height <= 0) return;
        var scale = screen.Scaling;
        var (width, height) = FitBrowser(area, scale);
        MinWidth = Math.Min(MinWidth, width);
        MinHeight = Math.Min(MinHeight, height);
        Width = width;
        Height = height;
        Position = new PixelPoint(area.X + Math.Max(0, (area.Width - (int)((width + 16) * scale)) / 2),
                                  area.Y + Math.Max(0, (area.Height - (int)((height + 48) * scale)) / 2));
    }

    internal WallpaperBrowserWindow(PanelClient main) : this()
    {
        _main = main;
        var http = new WallpaperHttpClient();
        var sources = WallpaperSourceRegistry.Create(http);
        _sourcePreferences = new SourcePreferences();
        var enabled = sources.Where(_sourcePreferences.IsEnabled).Select(s => s.Id);
        _browser = new WallpaperBrowserViewModel(http, new WallpaperSourceManager(sources, enabled));
        ResultsList.ItemsSource = _browser.Cards;
        BuildSourceSettings();
        RefreshSourceBox();
        if (_sourcePreferences.LoadError != null) StatusText.Text = _sourcePreferences.LoadError;
        UpdateControls();
        FolderText.Text = main.Settings.FolderPath;
        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _previewTimer.Tick += (_, _) => RefreshViewport();
        ResultsList.AddHandler(ScrollViewer.ScrollChangedEvent, (_, _) => WakePreviews());
        ResultsList.SizeChanged += (_, _) => WakePreviews();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty || e.Property == IsVisibleProperty) WakePreviews();
        };
        Closed += (_, _) =>
        {
            _previewTimer?.Stop();
            _browser?.StopPreviews();
            _closed = true;
            _operation?.Cancel();
            if (!_busy) _browser?.Dispose();
        };
        Activated += (_, _) =>
        {
            FolderText.Text = main.Settings.FolderPath;
            UpdateControls();
            WakePreviews();
        };
    }

    internal Task PendingOperation => _operationDone?.Task ?? Task.CompletedTask;
    internal void FolderChanged()
    {
        if (_main==null || _closed) return;
        FolderText.Text=_main.Settings.FolderPath;
        UpdateControls();
    }

    private void BuildSourceSettings()
    {
        foreach (var source in _browser!.Sources)
        {
            var row = new WrapPanel { Orientation = Orientation.Horizontal };
            var toggle = new CheckBox { Content = source.Name, IsChecked = _browser.IsSourceEnabled(source.Id),
                MinWidth = 130, VerticalAlignment = VerticalAlignment.Center };
            toggle.Click += (_, _) =>
            {
                if (_busy || _closed) return;
                ResultsList.SelectedItem = null;
                _browser.SetSourceEnabled(source.Id, toggle.IsChecked == true);
                RefreshSourceBox();
                StatusText.Text = "Forrásbeállítás módosítva. Indíts új keresést.";
                try { _sourcePreferences!.SetEnabled(source, toggle.IsChecked == true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { StatusText.Text = "A beállítás csak ebben a munkamenetben érvényes: " + ex.Message; }
                UpdateControls();
            };
            row.Children.Add(toggle);
            foreach (var link in source.PolicyLinks)
            {
                var button = new Button { Content = link.Label, Margin = new Avalonia.Thickness(3, 0, 0, 0) };
                button.Click += (_, _) => OpenPolicyLink(source, link);
                row.Children.Add(button);
            }
            SourceSettingsPanel.Children.Add(row);
        }
    }

    private void OpenPolicyLink(IWallpaperSource source, SourcePolicyLink link)
    {
        if (!WallpaperHttpClient.IsAllowed(link.Uri, source.AllowedDomains)) return;
        try { Process.Start(new ProcessStartInfo(link.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { StatusText.Text = ex.Message; }
    }

    private void RefreshSourceBox()
    {
        SourceBox.ItemsSource = new[] { "Minden aktív forrás" }
            .Concat(_browser!.EnabledSources.Select(s => s.Name)).ToArray();
        SourceBox.SelectedIndex = 0;
    }

    public async Task CloseAndDrainAsync()
    {
        var task = _operationDone?.Task;
        Close();
        if (task != null) await task;
    }

    private async void QueryBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_busy && _browser?.EnabledSources.Count > 0) { e.Handled = true; await SearchAsync(true); }
    }
    private async void Search_Click(object? sender, RoutedEventArgs e) => await SearchAsync(true);
    private async void More_Click(object? sender, RoutedEventArgs e) => await SearchAsync(false);
    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        _operation?.Cancel();
        _browser?.StopPreviews();
        UpdateControls();
    }

    private void RetryPreviews_Click(object? sender, RoutedEventArgs e)
    {
        _browser?.RetryPreviews();
        RefreshViewport();
    }

    private void WakePreviews()
    {
        if (_closed || _busy || _previewTimer == null || _browser == null || _browser.Cards.Count == 0) return;
        _previewTimer.Start();
    }

    // Rectangles are relative to the actual scroll viewport, not to the
    // entire WrapPanel, so offscreen cards do not trigger downloads.
    private void RefreshViewport()
    {
        _previewTimer?.Stop();
        if (_browser == null || _closed) return;
        bool waitingForLayout = false;
        if (!_busy)
        {
            if (!IsVisible || WindowState == Avalonia.Controls.WindowState.Minimized)
                _browser.UpdateViewport(Array.Empty<WallpaperCard>());
            else if (_browser.Cards.Count > 0)
            {
                var viewport = ResultsList.GetVisualDescendants().OfType<ScrollContentPresenter>().FirstOrDefault();
                if (viewport != null && viewport.Bounds.Width > 0 && viewport.Bounds.Height > 0)
                {
                    var containers = ResultsList.GetRealizedContainers().OfType<ListBoxItem>().ToArray();
                    // WrapPanel is non-virtualizing; fall back to actual visual
                    // containers if a theme does not expose them via the generator.
                    if (containers.Length == 0)
                        containers = viewport.GetVisualDescendants().OfType<ListBoxItem>().ToArray();
                    var visible = containers
                        .Select(container => (Card: container.DataContext as WallpaperCard ?? container.Content as WallpaperCard,
                            Position: container.TranslatePoint(new Point(0, 0), viewport),
                            Width: container.Bounds.Width, Height: container.Bounds.Height))
                        .Where(x => x.Card != null && x.Position.HasValue && x.Width > 0 && x.Height > 0)
                        .Where(x => x.Position!.Value.X < viewport.Bounds.Width &&
                            x.Position.Value.X + x.Width > 0 && x.Position.Value.Y < viewport.Bounds.Height + 240 &&
                            x.Position.Value.Y + x.Height > 0)
                        .OrderBy(x => x.Position!.Value.Y >= viewport.Bounds.Height ? 1 : 0)
                        .ThenBy(x => x.Position!.Value.Y).ThenBy(x => x.Position!.Value.X)
                        .Select(x => x.Card!).ToArray();
                    _browser.UpdateViewport(visible);
                    waitingForLayout = containers.Length == 0;
                }
                else waitingForLayout = true;
            }
        }
        var previewMessage = _browser.PreviewSummary;
        if (PreviewStatusText.Text != previewMessage) PreviewStatusText.Text = previewMessage;
        PreviewStatusText.IsVisible = !string.IsNullOrEmpty(previewMessage);
        CancelButton.IsEnabled = _busy || _browser.CanCancelPreviews;
        RetryPreviewsButton.IsEnabled = !_busy && _browser.Cards.Count > 0;
        if (waitingForLayout || _browser.CanCancelPreviews) WakePreviews();
    }

    private Task SearchAsync(bool reset) => RunAsync(async ct =>
    {
        var browser = _browser!;
        if (reset)
        {
            ResultsList.SelectedItem = null;
            var index = SourceBox.SelectedIndex - 1;
            var enabled = browser.EnabledSources;
            var sourceId = index >= 0 && index < enabled.Count ? enabled[index].Id : null;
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
            if (_main.IsInMediaFolder(path)) await _main.RefreshMediaLibraryAsync();
            else DownloadText.Text += "\nA célmappa időközben megváltozott.";
        }, detail: true);
    }

    private async void Apply_Click(object? sender, RoutedEventArgs e)
    {
        if (_downloadedPath == null || _main == null) return;
        ApplyButton.IsEnabled = false;
        var path = _downloadedPath;
        bool applied = await _main.ShowDownloadedWallpaperAsync(path);
        if (_closed || _downloadedPath != path) return;
        DownloadText.Text = applied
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
        _browser.SetForegroundBusy(true);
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
            _browser.SetForegroundBusy(false);
            if (_closed) _browser.Dispose();
            else
            {
                DownloadProgressBar.IsIndeterminate = false;
                UpdateControls();
                WakePreviews();
            }
            done.TrySetResult();
        }
    }

    private void UpdateControls()
    {
        if (_browser == null || _closed) return;
        SearchButton.IsEnabled = !_busy && _browser.EnabledSources.Count > 0;
        SourceSettingsPanel.IsEnabled = !_busy;
        QueryBox.IsEnabled = !_busy;
        SourceBox.IsEnabled = !_busy;
        ResultsList.IsEnabled = !_busy;
        MoreButton.IsEnabled = !_busy && _browser.CanLoadMore;
        CancelButton.IsEnabled = _busy || _browser.CanCancelPreviews;
        RetryPreviewsButton.IsEnabled = !_busy && _browser.Cards.Count > 0;
        OriginalButton.IsEnabled = !_busy && _selected != null;
        OptionsButton.IsEnabled = !_busy && _selected != null;
        QualityBox.IsEnabled = !_busy && QualityBox.ItemsSource != null;
        DownloadButton.IsEnabled = !_busy && _selected != null && QualityBox.SelectedItem is WallpaperDownloadOption;
        ApplyButton.IsEnabled = !_busy && _downloadedPath != null && _main?.IsInMediaFolder(_downloadedPath) == true;
    }
}
