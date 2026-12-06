using Plugin.BLE;
using Plugin.BLE.Abstractions;
using Plugin.BLE.Abstractions.Contracts;
using Plugin.BLE.Abstractions.EventArgs;

namespace RoboArmControl.Services;

public class BleTerminalService
{
    readonly IBluetoothLE _ble = CrossBluetoothLE.Current;
    readonly IAdapter _adapter = CrossBluetoothLE.Current.Adapter;

    IDevice? _device;
    ICharacteristic? _rx;
    ICharacteristic? _tx;
    int _chunkSize = 20;

    public event Action<IDevice>? DeviceFound;
    public event Action<byte[]>? DataReceived;
    public event Action<string>? Disconnected;

    public bool IsConnected => _device != null && _rx != null;
    public int ChunkSize => _chunkSize;

    public BleTerminalService()
    {
        _adapter.DeviceDiscovered += (s, e) => DeviceFound?.Invoke(e.Device);
        _adapter.DeviceConnectionLost += (s, e) => OnLost(e.Device, "зв'язок втрачено");
        _adapter.DeviceDisconnected += (s, e) => OnLost(e.Device, "пристрій відключився");
    }

    public async Task<bool> IsBluetoothOnAsync()
    {
        for (int i = 0; i < 20 && _ble.State == BluetoothState.Unknown; i++)
            await Task.Delay(100);
        return _ble.State == BluetoothState.On;
    }

    public async Task ScanAsync(int seconds, CancellationToken ct)
    {
        _adapter.ScanTimeout = seconds * 1000;
        _adapter.ScanMode = ScanMode.LowLatency;
        await _adapter.StartScanningForDevicesAsync(new ScanFilterOptions(), cancellationToken: ct);
    }

    public async Task StopScanAsync()
    {
        if (_adapter.IsScanning)
            await _adapter.StopScanningForDevicesAsync();
    }

    public async Task ConnectAsync(IDevice device, CancellationToken ct)
    {
        await StopScanAsync();
        await _adapter.ConnectToDeviceAsync(device, new ConnectParameters(autoConnect: false, forceBleTransport: true), ct);
        _device = device;

        try
        {
            try
            {
                int mtu = await device.RequestMtuAsync(247);
                _chunkSize = mtu > 23 ? mtu - 3 : 20;
            }
            catch
            {
                _chunkSize = 20;
            }

            var service = await device.GetServiceAsync(BleUuids.UartService, ct)
                ?? throw new InvalidOperationException("На пристрої немає UART-сервісу (NUS)");
            _rx = await service.GetCharacteristicAsync(BleUuids.UartRx)
                ?? throw new InvalidOperationException("Не знайдено RX-характеристику");
            _tx = await service.GetCharacteristicAsync(BleUuids.UartTx)
                ?? throw new InvalidOperationException("Не знайдено TX-характеристику");

            _rx.WriteType = _rx.Properties.HasFlag(CharacteristicPropertyType.Write)
                ? CharacteristicWriteType.WithResponse
                : CharacteristicWriteType.WithoutResponse;

            _tx.ValueUpdated += OnValueUpdated;
            await _tx.StartUpdatesAsync();
        }
        catch
        {
            await DisconnectAsync();
            throw;
        }
    }

    public async Task SendAsync(byte[] data)
    {
        if (_rx == null)
            throw new InvalidOperationException("Немає підключення");

        for (int i = 0; i < data.Length; i += _chunkSize)
        {
            var chunk = data.AsSpan(i, Math.Min(_chunkSize, data.Length - i)).ToArray();
            await _rx.WriteAsync(chunk);
        }
    }

    public async Task DisconnectAsync()
    {
        var device = _device;
        if (_tx != null)
        {
            _tx.ValueUpdated -= OnValueUpdated;
            try { await _tx.StopUpdatesAsync(); } catch { }
        }
        Reset();
        if (device != null)
        {
            try { await _adapter.DisconnectDeviceAsync(device); } catch { }
        }
    }

    void OnValueUpdated(object? sender, CharacteristicUpdatedEventArgs e)
    {
        var value = e.Characteristic.Value;
        if (value is { Length: > 0 })
            DataReceived?.Invoke(value.ToArray());
    }

    void OnLost(IDevice device, string reason)
    {
        if (_device == null || device.Id != _device.Id)
            return;
        if (_tx != null)
            _tx.ValueUpdated -= OnValueUpdated;
        Reset();
        Disconnected?.Invoke(reason);
    }

    void Reset()
    {
        _tx = null;
        _rx = null;
        _device = null;
        _chunkSize = 20;
    }
}
