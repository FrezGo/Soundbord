namespace Soundboard.Audio;

/// <summary>Eintrag für die Geräte-Auswahl. Id == null bedeutet "aus".</summary>
public sealed record AudioDevice(string? Id, string Name)
{
    public override string ToString() => Name;
}
