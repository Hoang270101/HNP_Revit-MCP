using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeRevit.Contracts;

namespace VibeRevit.Addin.Ribbon;

/// <summary>
/// Loads and caches frozen 32x32 (LargeImage) and 16x16 (Image) embedded PNG icons
/// for the Revit "Vibe MCP" ribbon panel.
/// </summary>
internal static class RibbonIcons
{
    private const string ResourcePrefix = "VibeRevit.Addin.Resources.Icons.";
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static (ImageSource? Large, ImageSource? Small) GetModeIcons(AccessMode mode) => mode switch
    {
        AccessMode.ReadOnly => GetPair("mode_readonly"),
        AccessMode.InfoWrite => GetPair("mode_infowrite"),
        AccessMode.FullWrite => GetPair("mode_fullwrite"),
        _ => GetPair("mode_readonly")
    };

    public static (ImageSource? Large, ImageSource? Small) GetProtectedIcons(bool allowOverride)
        => allowOverride ? GetPair("protected_override") : GetPair("protected_blocked");

    public static (ImageSource? Large, ImageSource? Small) GetScriptIcons(bool allowScript)
        => allowScript ? GetPair("script_on") : GetPair("script_off");

    public static (ImageSource? Large, ImageSource? Small) GetBridgeIcons(bool isRunning)
        => isRunning ? GetPair("bridge_on") : GetPair("bridge_off");

    public static (ImageSource? Large, ImageSource? Small) GetStatusIcons()
        => GetPair("status_logs");

    private static (ImageSource? Large, ImageSource? Small) GetPair(string baseName)
        => (Load($"{baseName}_32.png"), Load($"{baseName}_16.png"));

    private static ImageSource? Load(string fileName)
    {
        return Cache.GetOrAdd(fileName, static name =>
        {
            var asm = Assembly.GetExecutingAssembly();
            var fullResName = ResourcePrefix + name;
            using var stream = asm.GetManifestResourceStream(fullResName);
            if (stream is null)
            {
                return null;
            }

            // Copy to MemoryStream so BitmapImage can safely freeze and close immediately.
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            ms.Position = 0;

            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        });
    }
}
