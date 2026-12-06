namespace RoboArmControl.Services;

public static class BleUuids
{
    public static readonly Guid UartService = Guid.Parse("6E400001-B5A3-F393-E0A9-E50E24DCCA9E");

    public static readonly Guid UartRx = Guid.Parse("6E400002-B5A3-F393-E0A9-E50E24DCCA9E");

    public static readonly Guid UartTx = Guid.Parse("6E400003-B5A3-F393-E0A9-E50E24DCCA9E");
}
