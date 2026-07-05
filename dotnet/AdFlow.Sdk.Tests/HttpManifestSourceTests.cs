using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using AdFlow.Sdk;
using Xunit;

namespace AdFlow.Sdk.Tests;

/// <summary>HttpManifestSource の 200/失敗/TTL 挙動を検証する。</summary>
public class HttpManifestSourceTests : IDisposable
{
    private readonly string _dir;

    public HttpManifestSourceTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "adflow-http-" + Guid.NewGuid().ToString("N"));
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
    }

    private const string ManifestJson = """
    { "schemaVersion": 1, "slots": {}, "ads": { "a": { "id": "a", "type": "banner", "clickUrl": "https://x/" } } }
    """;

    private AdFlowOptions Options(TimeSpan? ttl = null) => new()
    {
        ContentBaseUrl = "https://cdn.example.com/adflow-content",
        CacheDirectory = _dir,
        ManifestTtl = ttl ?? TimeSpan.FromMinutes(15),
    };

    [Fact]
    public async Task 成功時はパースしてキャッシュに書き込む()
    {
        var handler = TestHttpHandler.WithResponse(HttpStatusCode.OK, ManifestJson);
        var src = new HttpManifestSource(Options(), handler);

        var m = await src.GetAsync(CancellationToken.None);

        Assert.True(m.Ads.ContainsKey("a"));
        // URL は ContentBaseUrl（末尾 / 正規化）＋ manifest.json
        Assert.Equal("https://cdn.example.com/adflow-content/manifest.json",
            handler.Requests[0].RequestUri!.ToString());
        // キャッシュファイルが書かれている
        Assert.True(File.Exists(Path.Combine(_dir, "manifest.json")));
    }

    [Fact]
    public async Task 失敗時はlast_goodキャッシュを返す()
    {
        // 先にキャッシュを用意
        new ManifestCache(_dir).Write(ManifestJson);

        var handler = TestHttpHandler.WithResponse(HttpStatusCode.InternalServerError, "boom");
        var src = new HttpManifestSource(Options(), handler);

        var m = await src.GetAsync(CancellationToken.None);
        Assert.True(m.Ads.ContainsKey("a"));
    }

    [Fact]
    public async Task 例外時もlast_goodを返す()
    {
        new ManifestCache(_dir).Write(ManifestJson);
        var handler = TestHttpHandler.Throwing();
        var src = new HttpManifestSource(Options(), handler);

        var m = await src.GetAsync(CancellationToken.None);
        Assert.True(m.Ads.ContainsKey("a"));
    }

    [Fact]
    public async Task 失敗かつキャッシュ無しはEmpty()
    {
        var handler = TestHttpHandler.WithResponse(HttpStatusCode.ServiceUnavailable, "boom");
        var src = new HttpManifestSource(Options(), handler);

        var m = await src.GetAsync(CancellationToken.None);
        Assert.Empty(m.Ads);
        Assert.Empty(m.Slots);
    }

    [Fact]
    public async Task TTL内は再取得しない()
    {
        var handler = TestHttpHandler.WithResponse(HttpStatusCode.OK, ManifestJson);
        var src = new HttpManifestSource(Options(TimeSpan.FromMinutes(15)), handler);

        await src.GetAsync(CancellationToken.None);
        await src.GetAsync(CancellationToken.None);

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task TTL経過後は再取得する()
    {
        var handler = TestHttpHandler.WithResponse(HttpStatusCode.OK, ManifestJson);
        // TTL=0 なら毎回再取得
        var src = new HttpManifestSource(Options(TimeSpan.Zero), handler);

        await src.GetAsync(CancellationToken.None);
        await src.GetAsync(CancellationToken.None);

        Assert.Equal(2, handler.CallCount);
    }
}
