using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AdFlow.Sdk;
using Xunit;

namespace AdFlow.Sdk.Tests;

/// <summary>AdFlowClient ファサードの API を検証する。</summary>
public class AdFlowClientTests
{
    private sealed class StubManifestSource : IManifestSource
    {
        private readonly Manifest _m;
        public StubManifestSource(Manifest m) => _m = m;
        public Task<Manifest> GetAsync(CancellationToken ct) => Task.FromResult(_m);
    }

    private static Manifest SingleSlotManifest()
    {
        var ad = new Ad
        {
            Id = "a",
            Type = AdType.Banner,
            ClickUrl = "https://example.com/a",
            Creative = new Creative { Image = "ads/a/banner.svg" },
            Ga = new GaAnalytics
            {
                ImpressionEvent = "imp_evt",
                ClickEvent = "clk_evt",
                Params = new Dictionary<string, object> { ["slot"] = "footer" },
            },
        };
        return new Manifest
        {
            Slots = new Dictionary<string, Slot>
            {
                ["footer"] = new Slot { Strategy = SlotStrategy.Single, AdIds = new[] { "a" } },
            },
            Ads = new Dictionary<string, Ad> { ["a"] = ad },
        };
    }

    private static AdFlowOptions Options() => new()
    {
        ContentBaseUrl = "https://cdn.example.com/adflow-content",
    };

    [Fact]
    public async Task GetAdAsync_SlotSelector経由で広告を返す()
    {
        var src = new StubManifestSource(SingleSlotManifest());
        using var client = new AdFlowClient(Options(), src, ga: null);

        var ad = await client.GetAdAsync("footer");
        Assert.NotNull(ad);
        Assert.Equal("a", ad!.Id);

        Assert.Null(await client.GetAdAsync("nope"));
    }

    [Fact]
    public async Task GetManifestAsync_sourceのmanifestを返す()
    {
        var src = new StubManifestSource(SingleSlotManifest());
        using var client = new AdFlowClient(Options(), src, ga: null);
        var m = await client.GetManifestAsync();
        Assert.True(m.Ads.ContainsKey("a"));
    }

    [Fact]
    public async Task TrackImpressionAsync_インプレッションイベントを送る()
    {
        var (ga, captured) = CapturingGa();
        var src = new StubManifestSource(SingleSlotManifest());
        using var client = new AdFlowClient(Options(), src, ga);

        var ad = await client.GetAdAsync("footer");
        await client.TrackImpressionAsync(ad!);

        Assert.Equal("imp_evt", captured.EventName);
        Assert.Equal("footer", captured.Params.GetProperty("slot").GetString());
    }

    [Fact]
    public async Task TrackClickAsync_クリックイベントを送る()
    {
        var (ga, captured) = CapturingGa();
        var src = new StubManifestSource(SingleSlotManifest());
        using var client = new AdFlowClient(Options(), src, ga);

        var ad = await client.GetAdAsync("footer");
        await client.TrackClickAsync(ad!);

        Assert.Equal("clk_evt", captured.EventName);
    }

    [Fact]
    public async Task Ga未設定なら計測はno_op()
    {
        var src = new StubManifestSource(SingleSlotManifest());
        using var client = new AdFlowClient(Options(), src, ga: null);
        var ad = await client.GetAdAsync("footer");
        // 例外なく完了すればよい
        await client.TrackImpressionAsync(ad!);
        await client.TrackClickAsync(ad!);
    }

    [Fact]
    public async Task ResolveImageUri_ベースURLと相対imageを結合する()
    {
        var src = new StubManifestSource(SingleSlotManifest());
        using var client = new AdFlowClient(Options(), src, ga: null);
        var ad = await client.GetAdAsync("footer");
        var uri = client.ResolveImageUri(ad!);
        Assert.Equal("https://cdn.example.com/adflow-content/ads/a/banner.svg", uri.ToString());
    }

    [Fact]
    public void ResolveImageUri_image無しはInvalidOperationException()
    {
        var src = new StubManifestSource(SingleSlotManifest());
        using var client = new AdFlowClient(Options(), src, ga: null);
        var ad = new Ad { Id = "x", ClickUrl = "https://x/", Creative = new Creative { Image = null } };
        Assert.Throws<InvalidOperationException>(() => client.ResolveImageUri(ad));
    }

    // --- ヘルパ: GaClient の送信内容を捕捉する ---
    private sealed class Captured
    {
        public string? EventName;
        public JsonElement Params;
    }

    private static (GaClient, Captured) CapturingGa()
    {
        var captured = new Captured();
        var handler = new TestHttpHandler(req =>
        {
            var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(body);
            var evt = doc.RootElement.GetProperty("events")[0];
            captured.EventName = evt.GetProperty("name").GetString();
            captured.Params = evt.GetProperty("params").Clone();
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        var ga = new GaClient(new GaOptions
        {
            MeasurementId = "G-X",
            ApiSecret = "s",
            ClientId = "c",
            Endpoint = "https://ga.example.com/mp/collect",
        }, handler);
        return (ga, captured);
    }
}
