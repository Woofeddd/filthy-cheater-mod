using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace FilthyCheater.Client;

/// <summary>What Path of Building takes besides the tree's own address: links of its build sites, its build code, poeurl.com. The sites and
/// their raw addresses are those of its BuildSiteTools.lua.</summary>
internal static partial class PobImport
{
    /// <summary>A tree of a build as an address <see cref="PassiveTree.NodesOf"/> reads; Active: the one the build shows first.</summary>
    public sealed record Tree(string Title, string Url, bool Active);

    sealed record Site(string Id, string Link, string Raw);

    const string Name = @"(?<id>[\w\-]+(?:/[\w\-]+)*)";

    // The id stands in "pob://<id>/<build>".
    static readonly Site[] Sites =
    [
        new("maxroll", $"maxroll\\.gg/poe/pob/{Name}", "https://maxroll.gg/poe/api/pob/{0}"),
        new("pobcodes", $"pob\\.codes/b/{Name}", "https://api.pob.codes/{0}/raw"),
        new("pobbin", $"pobb\\.in/{Name}", "https://pobb.in/pob/{0}"),
        new("poeninja", $"poe\\.ninja/(?:poe1/)?pob/{Name}", "https://poe.ninja/poe1/pob/raw/{0}"),
        new("pastebin", $"pastebin\\.com/{Name}", "https://pastebin.com/raw/{0}"),
        new("pastebinproxy", $"pastebinp\\.com/{Name}", "https://pastebinp.com/raw/{0}"),
        new("rentry", $"rentry\\.co/{Name}", "https://rentry.co/paste/{0}/raw"),
        new("poedb", $"poedb\\.tw/pob/{Name}", "https://poedb.tw/pob/{0}/raw"),
    ];

    [GeneratedRegex(@"^(?:https?://)?(?:www\.)?poeurl\.com/(?<id>\w+)/?$", RegexOptions.IgnoreCase)]
    private static partial Regex ShortUrl { get; }

    // zlib in Base64 starts with an e.
    [GeneratedRegex(@"^e[\w\-+/]{50,}=*$")]
    private static partial Regex Code { get; }

    [GeneratedRegex(@"\^(?:x[0-9A-Fa-f]{6}|\d)")]
    private static partial Regex ColorCode { get; }

    static readonly Lazy<HttpClient> Web = new(() =>
    {
        const int LargestAnswer = 4 << 20;
        var web = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = LargestAnswer,
        };
        web.DefaultRequestHeaders.UserAgent.ParseAdd("filthy-cheater-mod");
        return web;
    });

    /// <summary>The address of the raw build code behind a link; null: not one of the sites.</summary>
    public static string? RawUrl(string link)
    {
        foreach (Site site in Sites)
        {
            Match match = Regex.Match(link, $@"^(?:(?:https?://)?(?:www\.)?{site.Link}/?(?:[?#]\S*)?|pob:[/\\]*{site.Id}[/\\]+{Name})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (match.Success) return string.Format(site.Raw, match.Groups["id"].Value);
        }
        return null;
    }

    public static bool Takes(string text) => Code.IsMatch(text) || ShortUrl.IsMatch(text) || RawUrl(text) is not null;

    /// <summary>The trees of a link or code that <see cref="Takes"/>. Throws HttpRequestException, OperationCanceledException (time is up) or
    /// InvalidDataException.</summary>
    public static async Task<IReadOnlyList<Tree>> Load(string text)
    {
        if (ShortUrl.Match(text) is { Success: true } brief)
        {
            using HttpResponseMessage answer = await Web.Value.GetAsync($"http://poeurl.com/{brief.Groups["id"].Value}", HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            string to = answer.Headers.Location?.OriginalString ?? "";
            return PassiveTree.NodesOf(to) is not null ? [new Tree("", to, true)] : throw new InvalidDataException("poeurl.com does not know this link");
        }
        string code = RawUrl(text) is not { } url ? text : await Get(url).ConfigureAwait(false);
        return Trees(code);
    }

    static async Task<string> Get(string url)
    {
        // Only to the same site: the link may come from anybody.
        const int MostRedirects = 3;
        var at = new Uri(url);
        for (int i = 0; ; i++)
        {
            using HttpResponseMessage answer = await Web.Value.GetAsync(at).ConfigureAwait(false);
            if ((int)answer.StatusCode is >= 300 and < 400 && i < MostRedirects && answer.Headers.Location is { } location
                && new Uri(at, location) is { Scheme: "https" } next && (next.Host == at.Host || next.Host.EndsWith("." + at.Host, StringComparison.Ordinal)))
            {
                at = next;
                continue;
            }
            answer.EnsureSuccessStatusCode();
            return await answer.Content.ReadAsStringAsync().ConfigureAwait(false);
        }
    }

    /// <summary>The trees in a build code.</summary>
    public static IReadOnlyList<Tree> Trees(string code)
    {
        XElement build;
        try
        {
            using var xml = new StringReader(Unpack(code.Trim()));
            using var reader = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            build = XElement.Load(reader);
        }
        catch (Exception e) when (e is FormatException or XmlException) { throw new InvalidDataException("not a Path of Building code (is it complete?)", e); }
        if (build.Name.LocalName != "PathOfBuilding") throw new InvalidDataException("a build of another game");
        XElement[] specs = [.. build.Elements("Tree").Elements("Spec")];
        int active = (int)Number(build.Element("Tree")?.Attribute("activeSpec")) - 1;
        if (active < 0 || active >= specs.Length) active = 0;
        var trees = new List<Tree>();
        for (int i = 0; i < specs.Length; i++)
        {
            string? url = specs[i].Attribute("nodes") is { } nodes
                ? PassiveTree.UrlOf((byte)Number(specs[i].Attribute("classId")), (byte)Number(specs[i].Attribute("ascendClassId")),
                    nodes.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(n => uint.TryParse(n, out uint id) ? id : 0))
                : specs[i].Element("URL")?.Value.Trim();
            if (url is null || PassiveTree.NodesOf(url) is null) continue;
            trees.Add(new Tree(ColorCode.Replace(specs[i].Attribute("title")?.Value ?? "", "").Trim(), url, i == active));
        }
        return trees.Count > 0 ? trees : throw new InvalidDataException("the build has no passive tree");

        static uint Number(XAttribute? attribute) => uint.TryParse(attribute?.Value, out uint n) ? n : 0;
    }

    static string Unpack(string code)
    {
        const int LargestBuild = 32 << 20;
        using var unpacked = new ZLibStream(new MemoryStream(PassiveTree.FromBase64(code)), CompressionMode.Decompress);
        using var xml = new MemoryStream();
        byte[] part = new byte[81920];
        for (int read; (read = unpacked.Read(part)) > 0;)
        {
            xml.Write(part, 0, read);
            if (xml.Length > LargestBuild) throw new InvalidDataException("the build is too large");
        }
        return Encoding.UTF8.GetString(xml.GetBuffer(), 0, (int)xml.Length);
    }
}
