using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IbraDrop.Models;
using IbraDrop.Services;
using Microsoft.Win32;

namespace IbraDrop;

public partial class MainWindow : Window
{
    private const string TraktirUrl = "https://sociabuzz.com/ibraaaa1140";

    private readonly ShareHubService _hub = new();
    private readonly LocalWebServer _server;
    private readonly ObservableCollection<ShareItem> _feedItems = [];

    private DispatcherTimer? _toastTimer;
    private bool _isShuttingDown;
    private bool _suppressAdapterEvent;

    public MainWindow()
    {
        InitializeComponent();

        _server = new LocalWebServer(_hub);
        ListFeed.ItemsSource = _feedItems;

        _hub.ItemAdded += item => Dispatcher.BeginInvoke(() =>
        {
            _feedItems.Insert(0, item);
            UpdateEmptyState();
        });
        _hub.ItemRemoved += id => Dispatcher.BeginInvoke(() =>
        {
            var target = _feedItems.FirstOrDefault(x => x.Id == id);
            if (target != null) _feedItems.Remove(target);
            UpdateEmptyState();
        });
        _hub.ItemsCleared += () => Dispatcher.BeginInvoke(() =>
        {
            _feedItems.Clear();
            UpdateEmptyState();
        });
        _hub.ClientsChanged += clients => Dispatcher.BeginInvoke(() =>
        {
            ConnectedCountText.Text = $"{clients.Count} perangkat";
        });

        LoadAppIcon();
        TxtPinCode.Text = _hub.PinCode;
        UpdateEmptyState();

        Loaded += MainWindow_Loaded;
    }

    private void LoadAppIcon()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            string? icoRes = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("Assets.app.ico", StringComparison.OrdinalIgnoreCase));
            if (icoRes == null) return;

            using Stream? icoStream = asm.GetManifestResourceStream(icoRes);
            if (icoStream == null) return;

            using var ms = new MemoryStream();
            icoStream.CopyTo(ms);
            byte[] bytes = ms.ToArray();

            using var iconStream = new MemoryStream(bytes);
            using var drawingIcon = new System.Drawing.Icon(iconStream);
            var wpfIcon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                drawingIcon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            wpfIcon.Freeze();
            Icon = wpfIcon;
        }
        catch
        {
            // Gunakan ikon default jika gagal
        }
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        RefreshAdapters(selectBest: true);
        int freePort = NetworkHelper.FindAvailablePort(8765);
        TxtPort.Text = freePort.ToString();
        await StartServerAsync(freePort);
    }

    private void UpdateEmptyState()
    {
        TxtEmptyFeed.Visibility = _feedItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshAdapters(bool selectBest)
    {
        _suppressAdapterEvent = true;
        try
        {
            string? prevIp = (CmbAdapters.SelectedItem as NetworkAdapterOption)?.IpAddress;
            List<NetworkAdapterOption> adapters = NetworkHelper.GetAvailableIPv4Adapters();
            if (adapters.Count == 0)
            {
                adapters.Add(new NetworkAdapterOption
                {
                    Name = "Localhost",
                    IpAddress = "127.0.0.1"
                });
            }

            CmbAdapters.ItemsSource = adapters;
            if (!selectBest && !string.IsNullOrEmpty(prevIp))
            {
                var matched = adapters.FirstOrDefault(a => a.IpAddress == prevIp);
                CmbAdapters.SelectedItem = matched ?? adapters[0];
            }
            else
            {
                CmbAdapters.SelectedItem = adapters[0];
            }
        }
        finally
        {
            _suppressAdapterEvent = false;
        }
    }

    private string GetSelectedIp()
    {
        return (CmbAdapters.SelectedItem as NetworkAdapterOption)?.IpAddress ?? "127.0.0.1";
    }

    private async Task StartServerAsync(int port)
    {
        try
        {
            string ip = GetSelectedIp();
            await _server.StartAsync(ip, port);
            UpdateConnectionVisuals();
            ShowInlineToast($"Aktif di {ip}:{port}");
        }
        catch (Exception ex)
        {
            UpdateConnectionVisuals();
            MessageBox.Show(
                $"Gagal menyalakan server di port {port}:\n{ex.Message}",
                "IbraDrop",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void UpdateConnectionVisuals()
    {
        bool running = _server.IsRunning;
        _server.ActiveIp = GetSelectedIp();

        if (running)
        {
            StatusBadge.Background = new SolidColorBrush(Color.FromRgb(16, 46, 41));
            StatusBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
            StatusBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(110, 231, 183));
            StatusBadgeText.Text = "● Aktif";
            BtnToggleServer.Content = "Matikan Server";
            BtnToggleServer.Style = (Style)FindResource("DangerGhostButton");
        }
        else
        {
            StatusBadge.Background = new SolidColorBrush(Color.FromRgb(48, 22, 26));
            StatusBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(239, 68, 68));
            StatusBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(252, 165, 165));
            StatusBadgeText.Text = "● Nonaktif";
            BtnToggleServer.Content = "Nyalakan Server";
            BtnToggleServer.Style = (Style)FindResource("PrimaryButton");
        }

        TxtShareUrl.Text = _server.CurrentDisplayAddress;
        ImgQr.Source = QrHelper.GenerateBitmapImage(_server.CurrentShareUrl, 10);
    }

    private void ShowInlineToast(string msg)
    {
        TxtToastInline.Text = msg;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _toastTimer.Tick += (_, _) =>
        {
            TxtToastInline.Text = string.Empty;
            _toastTimer.Stop();
        };
        _toastTimer.Start();
    }

    private void CopyTextToClipboard(string? text, string toastMessage)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            Clipboard.SetText(text);
            ShowInlineToast(toastMessage);
        }
        catch
        {
            ShowInlineToast("Gagal menyalin");
        }
    }

    private void CmbAdapters_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressAdapterEvent) return;
        UpdateConnectionVisuals();
    }

    private void BtnRefreshAdapters_Click(object sender, RoutedEventArgs e)
    {
        RefreshAdapters(selectBest: true);
        UpdateConnectionVisuals();
        ShowInlineToast("IP diperbarui");
    }

    private async void BtnApplyPort_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(TxtPort.Text.Trim(), out int port) || port < 1024 || port > 65535)
        {
            MessageBox.Show("Port harus antara 1024 - 65535.", "IbraDrop", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        await StartServerAsync(port);
    }

    private async void BtnToggleServer_Click(object sender, RoutedEventArgs e)
    {
        if (_server.IsRunning)
        {
            await _server.StopAsync();
            UpdateConnectionVisuals();
            ShowInlineToast("Server dimatikan");
        }
        else
        {
            if (!int.TryParse(TxtPort.Text.Trim(), out int port) || port < 1024 || port > 65535)
            {
                port = NetworkHelper.FindAvailablePort(8765);
                TxtPort.Text = port.ToString();
            }
            await StartServerAsync(port);
        }
    }

    private void BtnCopyUrl_Click(object sender, RoutedEventArgs e)
    {
        CopyTextToClipboard(_server.CurrentDisplayAddress, "Alamat disalin");
    }

    private void ChkRequirePin_Changed(object sender, RoutedEventArgs e)
    {
        bool enabled = ChkRequirePin.IsChecked == true;
        _hub.RequirePin = enabled;
        PinPanel.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        UpdateConnectionVisuals();
    }

    private void BtnRegenPin_Click(object sender, RoutedEventArgs e)
    {
        _hub.PinCode = ShareHubService.GenerateRandomPin();
        TxtPinCode.Text = _hub.PinCode;
        UpdateConnectionVisuals();
        ShowInlineToast("PIN baru dibuat");
    }

    private void BtnChangeFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Pilih folder simpan file",
            InitialDirectory = _hub.ReceiveDirectory
        };
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            _hub.ReceiveDirectory = dlg.FolderName;
            Directory.CreateDirectory(dlg.FolderName);
            ShowInlineToast("Folder simpan diubah");
        }
    }

    private void BtnOpenSaveFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_hub.ReceiveDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_hub.ReceiveDirectory}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Tidak bisa membuka folder: {ex.Message}", "IbraDrop", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnAllowFirewall_Click(object sender, RoutedEventArgs e)
    {
        string exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
        if (string.IsNullOrEmpty(exePath)) return;
        int port = _server.IsRunning ? _server.Port : (int.TryParse(TxtPort.Text, out int p) ? p : 8765);
        FirewallHelper.TryAllowAppAndPortElevated(exePath, port, out string msg);
        MessageBox.Show(msg, "Windows Firewall", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void TxtMessageInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        TxtPlaceholder.Visibility = string.IsNullOrEmpty(TxtMessageInput.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void TxtMessageInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            SendHostTextFromInput();
        }
    }

    private void BtnSendText_Click(object sender, RoutedEventArgs e)
    {
        SendHostTextFromInput();
    }

    private void SendHostTextFromInput()
    {
        string text = TxtMessageInput.Text;
        if (string.IsNullOrWhiteSpace(text)) return;
        _hub.AddHostText(text);
        TxtMessageInput.Clear();
        ShowInlineToast("Teks terkirim");
    }

    private void BtnPickFiles_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Pilih file untuk dikirim",
            Multiselect = true
        };
        if (dlg.ShowDialog() == true)
        {
            AddFilesToShare(dlg.FileNames);
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            AddFilesToShare(paths);
        }
    }

    private void AddFilesToShare(IEnumerable<string> paths)
    {
        int count = 0;
        foreach (string path in paths)
        {
            if (File.Exists(path) && _hub.AddHostFile(path) != null) count++;
        }
        if (count > 0) ShowInlineToast($"{count} file siap diunduh");
    }

    private void BtnClearFeed_Click(object sender, RoutedEventArgs e)
    {
        _hub.ClearItems();
    }

    private void BtnDeleteItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
        {
            _hub.RemoveItem(id);
        }
    }

    private void BtnCopyItemText_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string text })
        {
            CopyTextToClipboard(text, "Teks disalin");
        }
    }

    private void BtnOpenFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string path } && File.Exists(path))
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
        }
    }

    private void BtnRevealFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string path } && File.Exists(path))
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); } catch { }
        }
    }

    private void BtnTraktir_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(TraktirUrl) { UseShellExecute = true });
        }
        catch { }
    }

    private async void Window_Closing(object sender, CancelEventArgs e)
    {
        if (_isShuttingDown) return;

        e.Cancel = true;
        _isShuttingDown = true;
        IsEnabled = false;
        Hide();

        try
        {
            await Task.WhenAny(_server.DisposeAsync().AsTask(), Task.Delay(2000));
        }
        catch
        {
            // Pastikan aplikasi tetap langsung berhenti saat ditutup
        }

        Application.Current.Shutdown();
    }
}
