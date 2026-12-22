using System.Reflection;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>Core > Font: 内置中文字体、LECE 自带字体，或 “fonts” 目录中的 .ttf 文件。字体像素大小由主题编辑器的滑块控制。</summary>
internal sealed class Fonts(IOverlayService overlay, string directory, CoreSettings settings, ThemeEditor themes) : IDisposable
{
    public const string Default = "Default";
    internal const string EmbeddedResourceName = "filthy-cheater-zh.NotoSansSC-Regular.ttf";
    static readonly int[] Sizes = [13, 15, 18, 22];
    string _loaded = "";
    OverlayFontHandle _font;

    public void ReadList()
    {
        settings.Font.Values.Clear();
        var shown = new List<string> { "默认（内嵌中文字体）" };
        settings.Font.Values.Add(Default);
        if (Directory.Exists(directory))
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*.ttf"))
            {
                settings.Font.Values.AddRange(Sizes.Select(s => $"{Path.GetFileNameWithoutExtension(file)}:{s}"));
                shown.AddRange(Sizes.Select(s => $"{Path.GetFileNameWithoutExtension(file)}:{s}"));
            }
        }
        settings.Font.DisplayNames = shown;
    }

    public void Push(IOverlayDraw ui, bool panel = false)
    {
        string wanted = settings.Font;
        if (wanted != _loaded)
        {
            Dispose();
            _loaded = wanted;
            int colon = wanted.LastIndexOf(':');
            if (colon > 0)
                _font = overlay.LoadFontFromFile(Path.Combine(directory, wanted[..colon] + ".ttf"), int.Parse(wanted[(colon + 1)..]));
            else if (wanted == Default)
                _font = LoadEmbedded();
        }
        ui.PushFont(_font, panel ? themes.PanelFontSize : themes.OverlayFontSize);
    }

    OverlayFontHandle LoadEmbedded()
    {
        try
        {
            using Stream? resource = typeof(Fonts).Assembly.GetManifestResourceStream(EmbeddedResourceName);
            if (resource is null)
            {
                DebugWindow.LogError("filthy-cheater-mod zh-CN: 客户端程序集中缺少内嵌中文字体。", 12f);
                return default;
            }
            using var bytes = new MemoryStream(checked((int)resource.Length));
            resource.CopyTo(bytes);
            OverlayFontHandle handle = overlay.LoadFontFromBytes(
                bytes.GetBuffer().AsSpan(0, checked((int)bytes.Length)),
                18f,
                OverlayFontGlyphRange.ChineseSimplified,
                mergeIntoPrevious: false);
            if (!handle.IsValid)
            {
                DebugWindow.LogError("filthy-cheater-mod zh-CN: LECE 未注册内嵌中文字体，中文可能无法显示。", 12f);
                return default;
            }
            return handle;
        }
        catch (Exception e)
        {
            DebugWindow.LogError("filthy-cheater-mod zh-CN: 无法加载内嵌中文字体：" + e.Message, 12f);
            return default;
        }
    }

    public void Dispose()
    {
        if (_font != default) overlay.DestroyFont(_font);
        _font = default;
    }
}
