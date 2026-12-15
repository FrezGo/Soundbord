using System.Windows;
using System.Windows.Media;

namespace Soundboard.Themes;

/// <summary>
/// Eine Farbpalette für „Material 3 Expressive“ (dunkles Farbschema nach den Material-3-Rollen).
/// Rosa sind die ursprünglichen Farben aus Material3Expressive.xaml; die anderen sind aus den Tonpaletten
/// (HCT) eines Grundtons abgeleitet: Primär Ton 80/20/30/90, Flächen neutral Ton 6/12/17/22, Umriss Ton 30/60.
/// </summary>
public sealed record M3Palette(
    string Id, string Name,
    Color Bg, Color Card, Color Surface, Color Hover, Color ComboHover,
    Color Border, Color BorderStrong, Color Text, Color Muted,
    Color Accent, Color OnAccent, Color AccentContainer, Color OnAccentContainer,
    Color Tonal, Color OnTonal, Color Inverse, Color OnInverse);

/// <summary>
/// Die wählbaren Paletten. Beim Start (nur im Design „Material 3 Expressive“) legt <see cref="Apply"/> ein
/// Wörterbuch mit allen Farb- und Pinsel-Schlüsseln der Palette hinter das Design. Fenster lösen ihre Farben über
/// die App-Ressourcen auf und finden so die Palette; das Design selbst nutzt dafür DynamicResource.
/// </summary>
public static class Material3Palettes
{
    public const string DefaultId = "rosa";

    public static IReadOnlyList<M3Palette> All { get; } = new[]
    {
        new M3Palette("rosa", "Rosa",
            C("#1A1114"), C("#271D20"), C("#32272B"), C("#3D3236"), C("#473B40"),
            C("#534247"), C("#A08C91"), C("#F0DEE2"), C("#D6C1C6"),
            C("#FFB0D0"), C("#5F1144"), C("#7C2A5A"), C("#FFD8E7"),
            C("#5A3F49"), C("#FFD9E4"), C("#F0DEE2"), C("#382E31")),
        new M3Palette("violett", "Violett",
            C("#13131A"), C("#1F1F27"), C("#2A2931"), C("#34343C"), C("#3D3D45"),
            C("#464554"), C("#908F9F"), C("#E4E1EC"), C("#C7C5D6"),
            C("#C1C1FF"), C("#242478"), C("#3B3D8F"), C("#E1DFFF"),
            C("#44445F"), C("#E1DFFF"), C("#E4E1EC"), C("#303038")),
        new M3Palette("blau", "Blau",
            C("#0F141A"), C("#1B2026"), C("#262A31"), C("#31353C"), C("#3A3E45"),
            C("#3F4753"), C("#89919E"), C("#DFE2EB"), C("#BFC7D5"),
            C("#A0C9FF"), C("#003259"), C("#00497F"), C("#D2E4FF"),
            C("#37485D"), C("#D2E4FE"), C("#DFE2EB"), C("#2C3137")),
        new M3Palette("gruen", "Grün",
            C("#10150D"), C("#1C2119"), C("#262C23"), C("#31362D"), C("#3A3F36"),
            C("#404A3A"), C("#8A9482"), C("#DFE4D7"), C("#C0CAB6"),
            C("#9AD680"), C("#0B3900"), C("#1C520A"), C("#B5F39A"),
            C("#3A4C32"), C("#D4E9C6"), C("#DFE4D7"), C("#2D3229")),
        new M3Palette("orange", "Orange",
            C("#1B110A"), C("#281D16"), C("#332820"), C("#3F322A"), C("#483B33"),
            C("#564335"), C("#A58C7C"), C("#F3DFD2"), C("#DDC1AF"),
            C("#FFB783"), C("#4F2500"), C("#703700"), C("#FFDCC5"),
            C("#5F4029"), C("#FFDCC5"), C("#F3DFD2"), C("#3A2E26")),
    };

    /// <summary>Die Palette, mit der die App gerade läuft (nur relevant im Design „Material 3 Expressive“).</summary>
    public static string ActiveId { get; private set; } = DefaultId;

    public static M3Palette Get(string? id) => All.FirstOrDefault(p => p.Id == id) ?? All[0];

    /// <summary>Legt die Palette über das geladene Design. Muss vor dem ersten Fenster laufen.</summary>
    public static void Apply(Application app, string? id)
    {
        var p = Get(id);
        ActiveId = p.Id;
        var d = new ResourceDictionary();

        void Set(string name, Color color)
        {
            d[name + "Color"] = color;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            d[name + "Brush"] = brush;
        }

        Set("Bg", p.Bg);
        Set("Card", p.Card);
        Set("Surface", p.Surface);
        Set("Hover", p.Hover);
        Set("ComboHover", p.ComboHover);
        Set("Border", p.Border);
        Set("BorderStrong", p.BorderStrong);
        Set("Text", p.Text);
        Set("Muted", p.Muted);
        Set("Subtle", p.BorderStrong);
        Set("Flash", p.AccentContainer);
        Set("Accent", p.Accent);
        Set("OnAccent", p.OnAccent);
        Set("AccentContainer", p.AccentContainer);
        Set("OnAccentContainer", p.OnAccentContainer);
        Set("Tonal", p.Tonal);
        Set("OnTonal", p.OnTonal);
        Set("Inverse", p.Inverse);
        Set("OnInverse", p.OnInverse);
        Set("Playing", p.Accent);
        Set("Inset", p.Bg);
        Set("Popup", p.Surface);
        d["RowHoverColor"] = p.Card;
        d["RowHoverBorderColor"] = p.Card;
        d["TileBorderColor"] = p.Card;
        d["TileHoverColor"] = p.Surface;
        d["TileHoverBorderColor"] = p.Surface;

        // Hinter das Design: bei gleichen Schlüsseln gewinnt das zuletzt eingehängte Wörterbuch.
        app.Resources.MergedDictionaries.Add(d);
    }

    /// <summary>Farben für die kleine Vorschau im Einstellungsfenster.</summary>
    public static ThemePreview Preview(M3Palette p) => new(
        p.Bg, p.Card, p.Card, p.Accent, p.OnAccent,
        p.AccentContainer, p.OnAccentContainer, p.Accent, p.Muted, p.Tonal,
        CardRadius: 14, ButtonRadius: -1, KeyRadius: 4);

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
