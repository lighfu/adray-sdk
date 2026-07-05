using System;
using System.IO;
using AdFlow.Sdk;
using Xunit;

namespace AdFlow.Sdk.Tests;

/// <summary>ManifestCache の read/write ラウンドトリップと堅牢性を検証する。</summary>
public class ManifestCacheTests : IDisposable
{
    private readonly string _dir;

    public ManifestCacheTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "adflow-cache-" + Guid.NewGuid().ToString("N"));
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
    }

    private const string Json = """
    { "schemaVersion": 1, "slots": {}, "ads": { "a": { "id": "a", "type": "banner", "clickUrl": "https://x/" } } }
    """;

    [Fact]
    public void 書込読込のラウンドトリップ()
    {
        var cache = new ManifestCache(_dir);
        cache.Write(Json);
        var m = cache.ReadLastGood();
        Assert.NotNull(m);
        Assert.True(m!.Ads.ContainsKey("a"));
    }

    [Fact]
    public void ファイル無しはnull()
    {
        var cache = new ManifestCache(_dir);
        Assert.Null(cache.ReadLastGood());
    }

    [Fact]
    public void 破損ファイルはnullで例外を投げない()
    {
        var cache = new ManifestCache(_dir);
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "manifest.json"), "{ this is not valid json ");
        Assert.Null(cache.ReadLastGood());
    }

    [Fact]
    public void 書込後は最終書込時刻を持つ()
    {
        var cache = new ManifestCache(_dir);
        Assert.Null(cache.LastWriteTimeUtc);
        cache.Write(Json);
        Assert.NotNull(cache.LastWriteTimeUtc);
    }
}
