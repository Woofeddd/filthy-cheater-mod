using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>Core > Font: LECE's own, or a .ttf file of the folder "fonts".</summary>
internal sealed class Fonts(IOverlayService overlay, string directory, CoreSettings settings) : IDisposable
{
    public const string Default = "Default";
    static readonly int[] Sizes = [13, 15, 18, 22];
    string _loaded = Default;
    OverlayFontHandle _font;

    public void ReadList()
    {
        settings.Font.Values.Clear();
        settings.Font.Values.Add(Default);
        if (!Directory.Exists(directory)) return;
        foreach (string file in Directory.EnumerateFiles(directory, "*.ttf"))
        {
            settings.Font.Values.AddRange(Sizes.Select(s => $"{Path.GetFileNameWithoutExtension(file)}:{s}"));
        }
    }

    public void Push(IOverlayDraw ui)
    {
        string wanted = settings.Font;
        if (wanted != _loaded)
        {
            Dispose();
            _loaded = wanted;
            int colon = wanted.LastIndexOf(':');
            if (colon > 0) _font = overlay.LoadFontFromFile(Path.Combine(directory, wanted[..colon] + ".ttf"), int.Parse(wanted[(colon + 1)..]));
        }
        ui.PushFont(_font);
    }

    public void Dispose()
    {
        if (_font != default) overlay.DestroyFont(_font);
        _font = default;
    }
}
