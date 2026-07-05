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

/// <summary>GaClient の GA4 MP 送信内容と失敗握り潰しを検証する。</summary>
public class GaClientTests
{
    private static GaOptions Options() => new()
    {
        MeasurementId = "G-TEST123",
        ApiSecret = "secret-xyz",
        ClientId = "client-abc",
        Endpoint = "https://ga.example.com/mp/collect",
    };

    [Fact]
    public async Task 送信先URLにmeasurement_idとapi_secretを付与する()
    {
        string? capturedBody = null;
        Uri? capturedUri = null;
        var handler = new TestHttpHandler(req =>
        {
            capturedUri = req.RequestUri;
            capturedBody = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        var ga = new GaClient(Options(), handler);
        await ga.SendAsync("ad_impression",
            new Dictionary<string, object> { ["campaign"] = "summer" }, CancellationToken.None);

        Assert.NotNull(capturedUri);
        var q = capturedUri!.Query;
        Assert.Contains("measurement_id=G-TEST123", q);
        Assert.Contains("api_secret=secret-xyz", q);
    }

    [Fact]
    public async Task bodyはclient_idとevents配列を持つ()
    {
        string? capturedBody = null;
        var handler = new TestHttpHandler(req =>
        {
            capturedBody = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        var ga = new GaClient(Options(), handler);
        await ga.SendAsync("ad_click",
            new Dictionary<string, object> { ["slot"] = "footer", ["n"] = 3L }, CancellationToken.None);

        Assert.NotNull(capturedBody);
        using var doc = JsonDocument.Parse(capturedBody!);
        var root = doc.RootElement;
        Assert.Equal("client-abc", root.GetProperty("client_id").GetString());
        var events = root.GetProperty("events");
        Assert.Equal(1, events.GetArrayLength());
        var evt = events[0];
        Assert.Equal("ad_click", evt.GetProperty("name").GetString());
        var prms = evt.GetProperty("params");
        Assert.Equal("footer", prms.GetProperty("slot").GetString());
        Assert.Equal(3, prms.GetProperty("n").GetInt32());
    }

    [Fact]
    public async Task ネットワーク例外でも例外を投げない()
    {
        var handler = TestHttpHandler.Throwing();
        var ga = new GaClient(Options(), handler);

        // 例外が伝播しないことを確認（完了すればOK）
        await ga.SendAsync("ad_impression",
            new Dictionary<string, object>(), CancellationToken.None);
    }

    [Fact]
    public async Task 非成功ステータスでも例外を投げない()
    {
        var handler = TestHttpHandler.WithResponse(HttpStatusCode.InternalServerError, "boom");
        var ga = new GaClient(Options(), handler);
        await ga.SendAsync("evt", new Dictionary<string, object>(), CancellationToken.None);
    }
}
