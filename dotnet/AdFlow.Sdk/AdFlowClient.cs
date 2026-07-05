using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace AdFlow.Sdk;

/// <summary>
/// AdFlow SDK の公開ファサード。manifest 取得・広告選択・GA 計測・画像 URL 解決をまとめる。
/// 取得・計測は例外を投げない（fire-and-forget）。
/// </summary>
public sealed class AdFlowClient : IDisposable
{
    private readonly AdFlowOptions _options;
    private readonly IManifestSource _source;
    private readonly GaClient? _ga;
    private readonly SlotSelector _selector = new();
    private readonly Uri _baseUri;
    private readonly bool _ownsSource;
    private readonly bool _ownsGa;

    /// <summary>本番用。HttpManifestSource と（Ga 設定があれば）GaClient を内部生成する。</summary>
    public AdFlowClient(AdFlowOptions options, HttpClient? http = null)
        : this(
            options,
            new HttpManifestSource(options),
            options?.Ga != null ? new GaClient(options.Ga) : null,
            ownsSource: true,
            ownsGa: options?.Ga != null)
    {
        // http パラメータは将来の差替用に受けるが、現状は HttpManifestSource が
        // 独自にハンドラを管理するため未使用。
        _ = http;
    }

    /// <summary>テスト用。IManifestSource と GaClient を注入する。</summary>
    public AdFlowClient(AdFlowOptions options, IManifestSource source, GaClient? ga = null)
        : this(options, source, ga, ownsSource: false, ownsGa: false)
    {
    }

    private AdFlowClient(AdFlowOptions options, IManifestSource source, GaClient? ga, bool ownsSource, bool ownsGa)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _ga = ga;
        _ownsSource = ownsSource;
        _ownsGa = ownsGa;

        var baseUrl = NormalizeBaseUrl(options.ContentBaseUrl);
        _baseUri = new Uri(baseUrl);
    }

    private static string NormalizeBaseUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return "/";
        }
        return url.EndsWith("/", StringComparison.Ordinal) ? url : url + "/";
    }

    /// <summary>現在の manifest を取得する（失敗時は last-good→Empty）。</summary>
    public Task<Manifest> GetManifestAsync(CancellationToken ct = default)
        => _source.GetAsync(ct);

    /// <summary>スロットに対する広告を 1 件選択する。対象が無ければ null。</summary>
    public async Task<Ad?> GetAdAsync(string slotId, CancellationToken ct = default)
    {
        var manifest = await _source.GetAsync(ct).ConfigureAwait(false);
        return _selector.Select(manifest, slotId, DateTimeOffset.UtcNow);
    }

    /// <summary>インプレッションを計測する。Ga 未設定なら no-op。</summary>
    public Task TrackImpressionAsync(Ad ad, CancellationToken ct = default)
        => TrackAsync(ad, ad?.Ga.ImpressionEvent, ct);

    /// <summary>クリックを計測する。Ga 未設定なら no-op。</summary>
    public Task TrackClickAsync(Ad ad, CancellationToken ct = default)
        => TrackAsync(ad, ad?.Ga.ClickEvent, ct);

    private Task TrackAsync(Ad? ad, string? eventName, CancellationToken ct)
    {
        if (_ga == null || ad == null || string.IsNullOrEmpty(eventName))
        {
            return Task.CompletedTask;
        }
        return _ga.SendAsync(eventName!, ad.Ga.Params, ct);
    }

    /// <summary>ContentBaseUrl と creative.image を結合した絶対 URL を返す。image が無ければ例外。</summary>
    public Uri ResolveImageUri(Ad ad)
    {
        if (ad == null)
        {
            throw new ArgumentNullException(nameof(ad));
        }
        if (string.IsNullOrEmpty(ad.Creative.Image))
        {
            throw new InvalidOperationException($"広告 '{ad.Id}' は creative.image を持たないため画像 URL を解決できません。");
        }
        return new Uri(_baseUri, ad.Creative.Image);
    }

    public void Dispose()
    {
        if (_ownsGa)
        {
            _ga?.Dispose();
        }
        if (_ownsSource && _source is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
