using Cheddar.Core.Hid;

namespace Cheddar.Core.Drivers;

/// <summary>Glorious Model O3 Wireless battery reports through its V3 receiver (3794:A300).</summary>
public sealed class GloriousO3Driver : IBatteryDriver
{
    public string Id => "glorious-o3";
    public string DisplayName => "Glorious Model O3 Wireless";
    public string Brand => "Glorious";
    public DriverStatus Status => DriverStatus.Experimental;

    public bool Matches(HidDeviceInfo info) =>
        info.VendorId == 0x3794 &&
        info.ProductId == 0xA300 &&
        info.UsagePage == 0xFF00 &&
        info.Usage == 0x0001 &&
        info.MaxFeatureReportSize >= 64;

    public string? ModelName(HidDeviceInfo info) => Matches(info) ? DisplayName : null;

    public BatteryReading? Read(HidDeviceInfo info)
    {
        if (!Matches(info)) return null;

        using var channel = HidChannel.Open(info);
        if (channel is null) return null;

        // Report 03, address the mouse through the receiver (BB), request battery (82).
        var request = new byte[64];
        request[0] = 0x03;
        request[1] = 0xBB;
        request[2] = 0x82;

        if (!channel.SetFeature(0x03, request)) return null;
        Wait.Ms(100);

        var reply = channel.GetFeature(0x03);
        var reading = reply is null ? null : ParseBattery(reply);
        if (reading is null) return null;

        // The dock battery belongs to the receiver, not the mouse; query it separately.
        request[1] = 0xAA;
        request[2] = 0xE2;
        if (!channel.SetFeature(0x03, request)) return reading;
        Wait.Ms(100);

        var dockReply = channel.GetFeature(0x03);
        var dockBattery = dockReply is null ? null : ParseDockBattery(dockReply);
        return dockBattery is null
            ? reading
            : reading with { Components = reading.Components!.Append(dockBattery).ToArray() };
    }

    /// <summary>Parses the built-in and swappable-pack battery levels from the O3 reply.</summary>
    public static BatteryReading? ParseBattery(byte[] reply)
    {
        if (reply.Length < 12 ||
            reply[0] != 0x03 ||
            reply[1] != 0xBB ||
            reply[2] != 0x82 ||
            reply[3] < 8)
            return null;

        var builtInPercent = reply[9];
        var packPercent = reply[5];
        if (builtInPercent > 100 || packPercent > 100) return null;

        var builtInCharging = ParseCharging(reply[8]);
        var packCharging = ParseCharging(reply[4]);
        var components = new[]
        {
            new BatteryComponentReading("Current Battery", packPercent, packCharging),
            new BatteryComponentReading("Built-in battery", builtInPercent, builtInCharging),
        };

        return new BatteryReading(
            builtInPercent,
            builtInCharging,
            Components: components);
    }

    /// <summary>Parses the receiver's dock battery reply, if a battery is present.</summary>
    public static BatteryComponentReading? ParseDockBattery(byte[] reply)
    {
        if (reply.Length < 8 ||
            reply[0] != 0x03 ||
            reply[1] != 0xAA ||
            reply[2] != 0xE2 ||
            reply[3] < 4 ||
            reply[4] is 0 or > 3 ||
            reply[5] > 100)
            return null;

        var charging = reply[4] switch
        {
            1 => true,
            2 or 3 => false,
            _ => (bool?)null,
        };
        return new BatteryComponentReading("Dock battery", reply[5], charging);
    }

    private static bool? ParseCharging(byte status) => status switch
    {
        1 => true,
        2 or 3 => false,
        _ => null,
    };
}
