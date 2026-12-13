using System.Globalization;

namespace System.Web.UI.WebControls;

/// <summary>
/// Represents an ARGB color. Equivalent in spirit to <c>System.Drawing.Color</c>
/// as used by ASP.NET Web Forms server controls.
/// </summary>
public readonly struct Color : IEquatable<Color>
{
    private readonly int _argb;
    private readonly bool _initialized;

    private Color(int argb) { _argb = argb; _initialized = true; }

    public static readonly Color Empty = default;

    // Named colors (System.Drawing.Color style).
    public static Color Black => Named["Black"];
    public static Color Blue => Named["Blue"];
    public static Color Brown => Named["Brown"];
    public static Color Cyan => Named["Aqua"];
    public static Color DarkBlue => Named["DarkBlue"];
    public static Color DarkGray => Named["DarkGray"];
    public static Color DarkGreen => Named["DarkGreen"];
    public static Color DarkRed => Named["DarkRed"];
    public static Color Fuchsia => Named["Fuchsia"];
    public static Color Gray => Named["Gray"];
    public static Color Green => Named["Green"];
    public static Color LightGray => Named["Silver"];
    public static Color Lime => Named["Lime"];
    public static Color Maroon => Named["Maroon"];
    public static Color Navy => Named["Navy"];
    public static Color Olive => Named["Olive"];
    public static Color Orange => Named["Orange"];
    public static Color Purple => Named["Purple"];
    public static Color Red => Named["Red"];
    public static Color Silver => Named["Silver"];
    public static Color Teal => Named["Teal"];
    public static Color Transparent => Named["White"];
    public static Color White => Named["White"];
    public static Color Yellow => Named["Yellow"];

    public bool IsEmpty => !_initialized;
    public byte R => (byte)((_argb >> 16) & 0xFF);
    public byte G => (byte)((_argb >> 8) & 0xFF);
    public byte B => (byte)(_argb & 0xFF);

    public static Color FromArgb(int argb) => new(unchecked((int)(0xFF000000 | (uint)argb)));
    public static Color FromArgb(int r, int g, int b) => new(unchecked((int)(0xFF000000 | ((uint)r << 16) | ((uint)g << 8) | (uint)b)));
    public static Color FromArgb(int a, int r, int g, int b) => new(unchecked((int)(((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | (uint)b)));
    public int ToArgb() => _argb;

    public string ToHexString() =>
        _initialized
            ? string.Format(CultureInfo.InvariantCulture, "#{0:x2}{1:x2}{2:x2}", R, G, B)
            : "";

    public override string ToString() => _initialized ? ToHexString() : "";

    public static Color Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Empty;
        value = value.Trim();
        if (value.StartsWith("#", StringComparison.Ordinal))
        {
            var hex = value[1..];
            if (hex.Length == 3)
                hex = string.Concat(hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]);
            return FromArgb(int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }

        if (Named.TryGetValue(value, out var named)) return named;
        throw new FormatException($"'{value}' is not a valid color.");
    }

    public static bool TryParse(string value, out Color color)
    {
        try { color = Parse(value); return true; }
        catch { color = Empty; return false; }
    }

    public bool Equals(Color other) => _argb == other._argb && _initialized == other._initialized;
    public override bool Equals(object obj) => obj is Color c && Equals(c);
    public override int GetHashCode() => _argb;

    private static readonly Dictionary<string, Color> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Black"] = FromArgb(0x000000),
        ["Blue"] = FromArgb(0x0000FF),
        ["Brown"] = FromArgb(0xA52A2A),
        ["DarkBlue"] = FromArgb(0x00008B),
        ["DarkGray"] = FromArgb(0xA9A9A9),
        ["DarkGreen"] = FromArgb(0x006400),
        ["DarkRed"] = FromArgb(0x8B0000),
        ["Fuchsia"] = FromArgb(0xFF00FF),
        ["Gray"] = FromArgb(0x808080),
        ["Green"] = FromArgb(0x008000),
        ["Lime"] = FromArgb(0x00FF00),
        ["Maroon"] = FromArgb(0x800000),
        ["Navy"] = FromArgb(0x000080),
        ["Olive"] = FromArgb(0x808000),
        ["Orange"] = FromArgb(0xFFA500),
        ["Purple"] = FromArgb(0x800080),
        ["Red"] = FromArgb(0xFF0000),
        ["Silver"] = FromArgb(0xC0C0C0),
        ["Teal"] = FromArgb(0x008080),
        ["White"] = FromArgb(0xFFFFFF),
        ["Yellow"] = FromArgb(0xFFFF00),
    };
}
