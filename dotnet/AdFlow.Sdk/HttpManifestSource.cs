using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace AdFlow.Sdk;

/// <summary>
/// HTTP で manifest を取得し、last-good キャッシュ・TTL を管理する IManifestSource 実装。
/// 200 はパース＋キャッシュ書込、失敗（非 2xx/例外）は last-good→Manifest.Empty。
/// TTL 内はネットワークへ再取得しない。取得は決して例外を投げない。
/// </summary>
public sealed class HttpManifestSource : IManifestSource, IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly ManifestCache _cache;
    private readonly TimeSpan _ttl;
    private readonly Uri _manifestUri;
    private readonly Func<DateTimeOffset> _clock;

    private readonly object _gate = new();
    private Manifest? _cached;
    private DateTimeOffset _lastFetchUtc = DateTimeOffset.MinValue;

    public HttpManifestSource(AdFlowOptions options, HttpMessageHandler? handler = null, Func<DateTimeOffset>? clock = null)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));

        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _ttl = options.ManifestTtl;

        var baseUrl = NormalizeBaseUrl(options.ContentBaseUrl);
        _manifestUri = new Uri(baseUrl + "manifest.json");

        var cacheDir = string.IsNullOrWhiteSpace(options.CacheDirectory)
            ? DefaultCacheDirectory()
            : options.CacheDirectory!;
        _cache = new ManifestCache(cacheDir);

        if (handler != null)
        {
            _http = new HttpClient(handler, disposeHandler: false);
            _ownsHttp = true;
        }
        else
        {
            _http = new HttpClient();
            _ownsHttp = true;
        }
        _http.Timeout = options.HttpTimeout;
    }

    /// <summary>末尾に必ず / を付けた形へ正規化する。</summary>
    private static string NormalizeBaseUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return "/";
        }
        return url.EndsWith("/", StringComparison.Ordinal) ? url : url + "/";
    }

    private static string DefaultCacheDirectory()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "AdFlow", "cache");
    }

    public async Task<Manifest> GetAsync(CancellationToken ct)
    {
        // TTL 内はメモリキャッシュを返す（ネットワークへ行かない）
        lock (_gate)
        {
            if (_cached != null && (_clock() - _lastFetchUtc) < _ttl)
            {
                return _cached;
            }
        }

        try
        {
            using var resp = await _http.GetAsync(_manifestUri, ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                var manifest = Manifest.Parse(json);
                _cache.Write(json);
                lock (_gate)
                {
                    _cached = manifest;
                    _lastFetchUtc = _clock();
                }
                return manifest;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // キャンセルは last-good で応答（例外を投げない方針）
        }
        catch
        {
            // ネットワーク例外・タイムアウト等は握り潰して last-good へ
        }

        // 失敗時: last-good キャッシュ → Manifest.Empty
        var lastGood = _cache.ReadLastGood();
        return lastGood ?? Manifest.Empty;
    }

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }
}
