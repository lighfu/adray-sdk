using System;

namespace AdFlow.Sdk;

/// <summary>AdFlowClient の構成オプション。</summary>
public sealed class AdFlowOptions
{
    /// <summary>content 配信のベース URL（末尾 / は正規化される）。</summary>
    public required string ContentBaseUrl { get; init; }

    /// <summary>GA4 計測オプション。null なら計測は no-op。</summary>
    public GaOptions? Ga { get; init; }

    /// <summary>キャッシュディレクトリ。null なら %LocalAppData%/AdFlow/cache。</summary>
    public string? CacheDirectory { get; init; }

    /// <summary>manifest 再取得の TTL。</summary>
    public TimeSpan ManifestTtl { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>HTTP タイムアウト。</summary>
    public TimeSpan HttpTimeout { get; init; } = TimeSpan.FromSeconds(10);
}

/// <summary>GA4 Measurement Protocol 用オプション。</summary>
public sealed class GaOptions
{
    public required string MeasurementId { get; init; }
    public required string ApiSecret { get; init; }
    public required string ClientId { get; init; }
    public string Endpoint { get; init; } = "https://www.google-analytics.com/mp/collect";
}
