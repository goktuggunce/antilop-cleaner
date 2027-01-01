using System.Globalization;
namespace AntilopCleaner.Core;

public static class Language
{
    public static bool English { get; set; }
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(English ? "en-US" : "tr-TR");
}

/// <summary>İki dilli metin. Ekrana yazılırken seçili dile çevrilir.</summary>
public sealed record Text(string Tr, string En)
{
    public override string ToString() => Language.English ? En : Tr;
}

public static class AppNames
{
    public static string Of(string process) => process.ToLowerInvariant() switch
    {
        "chrome" => "Chrome", "msedge" => "Edge", "brave" => "Brave", "opera" => "Opera", "firefox" => "Firefox",
        "steam" or "steamwebhelper" => "Steam", "epicgameslauncher" or "epicwebhelper" => "Epic Games",
        "discord" or "discordptb" or "discordcanary" => "Discord", "uvx" => "uv", _ => process
    };
}
