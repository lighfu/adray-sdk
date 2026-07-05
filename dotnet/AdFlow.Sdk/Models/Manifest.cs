using System;
using System.Collections.Generic;

namespace AdFlow.Sdk;

/// <summary>スロット選択戦略。</summary>
public enum SlotStrategy
{
    Single = 0,
    Rotate,
    Weighted,
}

/// <summary>スロット定義（戦略＋対象広告 ID 列）。</summary>
public sealed class Slot
{
    public SlotStrategy Strategy { get; init; }
    public IReadOnlyList<string> AdIds { get; init; } = Array.Empty<string>();
}

/// <summary>配信インデックス。スロットと広告の集合。</summary>
public sealed class Manifest
{
    public int SchemaVersion { get; init; } = 1;
    public DateTimeOffset? GeneratedAt { get; init; }
    public IReadOnlyDictionary<string, Slot> Slots { get; init; } = new Dictionary<string, Slot>();
    public IReadOnlyDictionary<string, Ad> Ads { get; init; } = new Dictionary<string, Ad>();

    /// <summary>空 Manifest（オフライン時のフォールバック）。</summary>
    public static readonly Manifest Empty = new();

    /// <summary>
    /// JSON 文字列を Manifest に変換する。未知キーは無視し、
    /// type/strategy は大文字小文字を無視して解釈する。パース不能時は <see cref="Empty"/> を返す（例外を投げない）。
    /// </summary>
    public static Manifest Parse(string json) => ManifestJson.Parse(json);
}
