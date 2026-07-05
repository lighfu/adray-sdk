using System;
using System.Collections.Generic;

namespace AdFlow.Sdk;

/// <summary>広告フォーマット種別。未知値は <see cref="Unknown"/> に落とす。</summary>
public enum AdType
{
    Unknown = 0,
    Banner,
    Square,
    Text,
    Native,
}

/// <summary>広告クリエイティブ（画像・テキスト等）。</summary>
public sealed class Creative
{
    public string? Image { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public string? Alt { get; init; }
    public string? Text { get; init; }
    public string? Cta { get; init; }
}

/// <summary>GA4 計測設定（イベント名・追加パラメータ）。</summary>
public sealed class GaAnalytics
{
    public string ImpressionEvent { get; init; } = "ad_impression";
    public string ClickEvent { get; init; } = "ad_click";
    public IReadOnlyDictionary<string, object> Params { get; init; } = new Dictionary<string, object>();
}

/// <summary>1 件の広告。</summary>
public sealed class Ad
{
    public required string Id { get; init; }
    public AdType Type { get; init; }
    public bool Enabled { get; init; } = true;
    public double Weight { get; init; } = 1;
    public int Priority { get; init; }
    public DateTimeOffset? ScheduleStart { get; init; }
    public DateTimeOffset? ScheduleEnd { get; init; }
    public Creative Creative { get; init; } = new();
    public required string ClickUrl { get; init; }
    public GaAnalytics Ga { get; init; } = new();
}
