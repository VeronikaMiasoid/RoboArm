namespace RoboArmControl.Services;

public static class BlePermissions
{
    public static async Task<bool> EnsureAsync()
    {
#if ANDROID
        var status = await Permissions.CheckStatusAsync<AndroidBlePermission>();
        if (status != PermissionStatus.Granted)
            status = await Permissions.RequestAsync<AndroidBlePermission>();
        return status == PermissionStatus.Granted;
#else
        await Task.CompletedTask;
        return true;
#endif
    }
}

#if ANDROID
public class AndroidBlePermission : Permissions.BasePlatformPermission
{
    public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
        OperatingSystem.IsAndroidVersionAtLeast(31)
            ? new[]
            {
                (global::Android.Manifest.Permission.BluetoothScan, true),
                (global::Android.Manifest.Permission.BluetoothConnect, true)
            }
            : new[]
            {
                (global::Android.Manifest.Permission.AccessFineLocation, true)
            };
}
#endif
