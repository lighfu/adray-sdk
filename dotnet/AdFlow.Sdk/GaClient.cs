using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AdFlow.Sdk;

/// <summary>
/// GA4 Measurement Protocol 送信クライアント。
/// URL は endpoint に measurement_id / api_secret をクエリ付与、body は
/// { client_id, events:[{ name, params }] }。送信失敗は全て握り潰す（例外を投げない）。
/// </summary>
public sealed class GaClient : IDisposable
{
    private readonly GaOptions _options;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly Uri _collectUri;

    public GaClient(GaOptions options, HttpMessageHandler? handler = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));

        var sep = _options.Endpoint.Contains("?") ? "&" : "?";
        var url = _options.Endpoint
                  + sep
                  + "measurement_id=" + Uri.EscapeDataString(_options.MeasurementId)
                  + "&api_secret=" + Uri.EscapeDataString(_options.ApiSecret);
        _collectUri = new Uri(url);

        if (handler != null)
        {
            _http = new HttpClient(handler, disposeHandler: false);
        }
        else
        {
            _http = new HttpClient();
        }
        _ownsHttp = true;
    }

    /// <summary>
    /// 1 イベントを送信する。失敗（例外・非成功ステータス）は握り潰し、例外を投げない。
    /// </summary>
    public async Task SendAsync(string eventName, IReadOnlyDictionary<string, object> parameters, CancellationToken ct = default)
    {
        try
        {
            var evt = new Dictionary<string, object?>
            {
                ["name"] = eventName,
                ["params"] = parameters ?? new Dictionary<string, object>(),
            };
            var payload = new Dictionary<string, object?>
            {
                ["client_id"] = _options.ClientId,
                ["events"] = new[] { evt },
            };

            var json = JsonSerializer.Serialize(payload);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var resp = await _http.PostAsync(_collectUri, content, ct).ConfigureAwait(false);
            // 非成功ステータスも黙って無視（計測は fire-and-forget）
        }
        catch
        {
            // ネットワーク例外・タイムアウト等を全て握り潰す
        }
    }

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }
}
