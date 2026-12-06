using Plugin.BLE.Abstractions.Contracts;

namespace RoboArmControl.Models;

public class DeviceItem
{
    public DeviceItem(IDevice device)
    {
        Device = device;
    }

    public IDevice Device { get; }
    public string Name => string.IsNullOrWhiteSpace(Device.Name) ? "(без імені)" : Device.Name;
    public string Id => Device.Id.ToString();
    public string RssiText => $"{Device.Rssi} dBm";
}
