using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Input;
using Plugin.BLE.Abstractions.Contracts;
using RoboArmControl.Models;
using RoboArmControl.Services;

namespace RoboArmControl.ViewModels;

public class ArmViewModel : INotifyPropertyChanged
{
    const int MaxLines = 300;
    const int ScanSeconds = 10;
    const string DeviceName = "RoboArm";
    const int GripperOpen = 15;
    const int GripperClosed = 118;

    static readonly Brush OnlineBrush = new SolidColorBrush(Color.FromArgb("#2EB872"));
    static readonly Brush OfflineBrush = new SolidColorBrush(Color.FromArgb("#9AA0A6"));

    readonly BleTerminalService _ble;
    readonly SemaphoreSlim _sendLock = new(1, 1);
    readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
    readonly StringBuilder _rxLine = new();
    int _flushVersion;
    CancellationTokenSource? _scanCts;
    CancellationTokenSource? _speedDelay;

    public ObservableCollection<DeviceItem> Devices { get; } = new();
    public ObservableCollection<TerminalLine> Lines { get; } = new();
    public List<JointViewModel> Joints { get; }

    public ICommand ScanCommand { get; }
    public ICommand DisconnectCommand { get; }
    public ICommand HomeCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand StatusCommand { get; }
    public ICommand SendCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand ToggleLogCommand { get; }

    public ArmViewModel(BleTerminalService ble)
    {
        _ble = ble;
        _ble.DeviceFound += d => MainThread.BeginInvokeOnMainThread(() => AddDevice(d));
        _ble.DataReceived += data => MainThread.BeginInvokeOnMainThread(() => OnData(data));
        _ble.Disconnected += reason => MainThread.BeginInvokeOnMainThread(() =>
        {
            FlushRx();
            IsConnected = false;
            StatusText = "Зв'язок втрачено";
            AddLine(LineKind.Error, $"Відключено: {reason}");
        });

        Joints = new List<JointViewModel>
        {
            new(1, "Основа", "Поворот вліво і вправо", 10, 170, 100, SendAsync),
            new(2, "Плече", "Підйом руки", 10, 110, 60, SendAsync),
            new(3, "Передпліччя", "Нахил передньої частини", 10, 80, 70, SendAsync),
            new(4, "Захват", "Відкрито 15°, закрито 118°", GripperOpen, GripperClosed, 65, SendAsync),
        };

        ScanCommand = new Command(async () => await ScanAsync());
        DisconnectCommand = new Command(async () => await DisconnectAsync());
        HomeCommand = new Command(async () =>
        {
            await SendAsync("home");
            foreach (var j in Joints) j.SetSilently(j.Home);
        });
        OpenCommand = new Command(async () =>
        {
            await SendAsync("open");
            Joints[3].SetSilently(GripperOpen);
        });
        CloseCommand = new Command(async () =>
        {
            await SendAsync("close");
            Joints[3].SetSilently(GripperClosed);
        });
        StopCommand = new Command(async () => await SendAsync("off all"));
        StatusCommand = new Command(async () => await SendAsync("status"));
        SendCommand = new Command(async () =>
        {
            var text = InputText;
            InputText = string.Empty;
            await SendAsync(text);
        });
        ClearCommand = new Command(() => Lines.Clear());
        ToggleLogCommand = new Command(() => ShowLog = !ShowLog);

        AddLine(LineKind.Info, "Натисніть «Підключити» і виберіть RoboArm");
    }

    string _statusText = "Не підключено";
    public string StatusText { get => _statusText; set => Set(ref _statusText, value); }

    bool _isScanning;
    public bool IsScanning
    {
        get => _isScanning;
        set { if (Set(ref _isScanning, value)) OnPropertyChanged(nameof(ScanButtonText)); }
    }

    public string ScanButtonText => IsScanning ? "Стоп" : "Підключити";

    bool _isConnected;
    public bool IsConnected
    {
        get => _isConnected;
        set
        {
            if (!Set(ref _isConnected, value)) return;
            OnPropertyChanged(nameof(IsNotConnected));
            OnPropertyChanged(nameof(StatusBrush));
        }
    }

    public bool IsNotConnected => !IsConnected;
    public Brush StatusBrush => IsConnected ? OnlineBrush : OfflineBrush;

    bool _isBusy;
    public bool IsBusy { get => _isBusy; set => Set(ref _isBusy, value); }

    bool _showLog;
    public bool ShowLog
    {
        get => _showLog;
        set { if (Set(ref _showLog, value)) OnPropertyChanged(nameof(LogButtonText)); }
    }

    public string LogButtonText => ShowLog ? "Сховати журнал" : "Показати журнал";

    string _inputText = string.Empty;
    public string InputText { get => _inputText; set => Set(ref _inputText, value); }

    double _speedLevel = 7;
    public double SpeedLevel
    {
        get => _speedLevel;
        set
        {
            double v = Math.Round(value);
            if (!Set(ref _speedLevel, v)) return;
            OnPropertyChanged(nameof(SpeedText));
            SendSpeedLater();
        }
    }

    public string SpeedText => $"{(int)_speedLevel} / 10";

    DeviceItem? _selectedDevice;
    public DeviceItem? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (!Set(ref _selectedDevice, value) || value == null) return;
            _ = ConnectAsync(value);
        }
    }

    async Task ScanAsync()
    {
        if (IsScanning)
        {
            _scanCts?.Cancel();
            return;
        }
        if (!await BlePermissions.EnsureAsync())
        {
            StatusText = "Немає дозволу на Bluetooth";
            return;
        }
        if (!await _ble.IsBluetoothOnAsync())
        {
            StatusText = "Увімкніть Bluetooth";
            return;
        }

        Devices.Clear();
        IsScanning = true;
        StatusText = "Пошук…";
        _scanCts = new CancellationTokenSource();
        try
        {
            await _ble.ScanAsync(ScanSeconds, _scanCts.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AddLine(LineKind.Error, "Помилка пошуку: " + ex.Message);
        }
        finally
        {
            IsScanning = false;
            _scanCts?.Dispose();
            _scanCts = null;
            if (!IsConnected && !IsBusy)
                StatusText = Devices.Count == 0 ? "RoboArm не знайдено" : "Виберіть пристрій";
        }
    }

    void AddDevice(IDevice device)
    {
        if (string.IsNullOrWhiteSpace(device.Name)) return;
        if (Devices.Any(d => d.Device.Id == device.Id)) return;

        var item = new DeviceItem(device);
        if (device.Name == DeviceName)
        {
            Devices.Insert(0, item);
            SelectedDevice = item;
        }
        else
        {
            Devices.Add(item);
        }
    }

    async Task ConnectAsync(DeviceItem item)
    {
        if (IsBusy || IsConnected) return;
        IsBusy = true;
        _scanCts?.Cancel();
        StatusText = "Підключення…";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await _ble.ConnectAsync(item.Device, cts.Token);
            IsConnected = true;
            StatusText = item.Name;
            AddLine(LineKind.Info, "Підключено. Натисніть «Додому», щоб увімкнути сервоприводи");
        }
        catch (Exception ex)
        {
            StatusText = "Не вдалося підключитися";
            AddLine(LineKind.Error, ex.Message);
        }
        finally
        {
            IsBusy = false;
            SelectedDevice = null;
        }
    }

    async Task DisconnectAsync()
    {
        FlushRx();
        await _ble.DisconnectAsync();
        IsConnected = false;
        StatusText = "Не підключено";
        AddLine(LineKind.Info, "Відключено");
    }

    async Task SendAsync(string? text, bool quiet = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (!IsConnected)
        {
            StatusText = "Спочатку натисніть «Підключити»";
            return;
        }

        await _sendLock.WaitAsync();
        try
        {
            await _ble.SendAsync(Encoding.UTF8.GetBytes(text.Trim() + "\n"));
            if (!quiet) AddLine(LineKind.Sent, text.Trim());
        }
        catch (Exception ex)
        {
            AddLine(LineKind.Error, "Помилка надсилання: " + ex.Message);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    async void SendSpeedLater()
    {
        _speedDelay?.Cancel();
        var cts = new CancellationTokenSource();
        _speedDelay = cts;
        try
        {
            await Task.Delay(300, cts.Token);
            int msPerDegree = 55 - 5 * (int)_speedLevel;
            await SendAsync($"speed {msPerDegree}", true);
        }
        catch (TaskCanceledException) { }
    }

    void OnData(byte[] data)
    {
        var chars = new char[_decoder.GetCharCount(data, 0, data.Length)];
        _decoder.GetChars(data, 0, data.Length, chars, 0);
        foreach (char ch in chars)
        {
            if (ch == '\n') FlushRx();
            else if (ch != '\r') _rxLine.Append(ch);
        }
        if (_rxLine.Length > 0) FlushLater();
    }

    async void FlushLater()
    {
        int version = ++_flushVersion;
        await Task.Delay(300);
        if (version == _flushVersion) FlushRx();
    }

    void FlushRx()
    {
        if (_rxLine.Length == 0) return;
        string line = _rxLine.ToString();
        _rxLine.Clear();

        if (line.StartsWith("OK servo") || line.StartsWith("OK speed")) return;
        AddLine(line.StartsWith("ERR") ? LineKind.Error : LineKind.Received, line);
    }

    void AddLine(LineKind kind, string text)
    {
        Lines.Add(new TerminalLine(kind, text));
        while (Lines.Count > MaxLines) Lines.RemoveAt(0);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}
