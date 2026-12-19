namespace WavyFi.Wlan;

/// <summary>
/// Names for the WPS Primary Device Type attribute, which access points and
/// WiFi Direct peers both use to say what kind of device they are.
/// </summary>
public static class WpsDeviceType
{
    public static string DescribeCategory(int category) => category switch
    {
        1 => "Computer",
        2 => "Input device",
        3 => "Printer/Scanner",
        4 => "Camera",
        5 => "Storage",
        6 => "Network device",
        7 => "Display/TV",
        8 => "Multimedia device",
        9 => "Gaming device",
        10 => "Phone",
        11 => "Audio device",
        12 => "Dock",
        _ => "Other device",
    };

    /// <summary>The full 8-byte attribute: category(2), OUI + type(4),
    /// subcategory(2), all big-endian. Network equipment is narrowed down to
    /// its kind when the subcategory is one the WiFi Alliance defined.</summary>
    public static string Describe(ReadOnlySpan<byte> primaryDeviceType)
    {
        if (primaryDeviceType.Length < 2) return "";
        int category = (primaryDeviceType[0] << 8) | primaryDeviceType[1];
        if (category == 0) return "";

        bool wfaSubcategory = primaryDeviceType.Length >= 8 &&
            primaryDeviceType[2] == 0x00 && primaryDeviceType[3] == 0x50 &&
            primaryDeviceType[4] == 0xF2 && primaryDeviceType[5] == 0x04;
        if (category == 6 && wfaSubcategory)
        {
            int subcategory = (primaryDeviceType[6] << 8) | primaryDeviceType[7];
            switch (subcategory)
            {
                case 1: return "Access point";
                case 2: return "Router";
                case 3: return "Switch";
                case 4: return "Gateway";
                case 5: return "Bridge";
            }
        }
        return DescribeCategory(category);
    }
}
