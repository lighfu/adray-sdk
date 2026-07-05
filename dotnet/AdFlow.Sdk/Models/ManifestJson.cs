using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AdFlow.Sdk;

/// <summary>
/// Manifest の JSON 変換（System.Text.Json）。
/// JsonStringEnumConverter は使わず、type/strategy を手動で大文字小文字無視解釈し、
/// 未知の type は <see cref="AdType.Unknown"/> にマップする。未知キーは無視。
/// </summary>
internal static class ManifestJson
{
    public static Manifest Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Manifest.Empty;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Manifest.Empty;
            }

            var slots = new Dictionary<string, Slot>(StringComparer.Ordinal);
            if (root.TryGetProperty("slots", out var slotsEl) && slotsEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in slotsEl.EnumerateObject())
                {
                    slots[prop.Name] = ParseSlot(prop.Value);
                }
            }

            var ads = new Dictionary<string, Ad>(StringComparer.Ordinal);
            if (root.TryGetProperty("ads", out var adsEl) && adsEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in adsEl.EnumerateObject())
                {
                    var ad = ParseAd(prop.Name, prop.Value);
                    if (ad != null)
                    {
                        ads[prop.Name] = ad;
                    }
                }
            }

            return new Manifest
            {
                SchemaVersion = GetInt(root, "schemaVersion") ?? 1,
                GeneratedAt = GetDateTimeOffset(root, "generatedAt"),
                Slots = slots,
                Ads = ads,
            };
        }
        catch (JsonException)
        {
            return Manifest.Empty;
        }
        catch (Exception)
        {
            return Manifest.Empty;
        }
    }

    private static Slot ParseSlot(JsonElement el)
    {
        var strategy = SlotStrategy.Single;
        if (el.ValueKind == JsonValueKind.Object &&
            el.TryGetProperty("strategy", out var stratEl) && stratEl.ValueKind == JsonValueKind.String)
        {
            strategy = ParseStrategy(stratEl.GetString());
        }

        var adIds = new List<string>();
        if (el.ValueKind == JsonValueKind.Object &&
            el.TryGetProperty("adIds", out var idsEl) && idsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in idsEl.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    var s = item.GetString();
                    if (s != null)
                    {
                        adIds.Add(s);
                    }
                }
            }
        }

        return new Slot { Strategy = strategy, AdIds = adIds };
    }

    private static Ad? ParseAd(string key, JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        // id が無ければキー名を採用
        var id = GetString(el, "id") ?? key;
        var clickUrl = GetString(el, "clickUrl") ?? string.Empty;

        var creative = new Creative();
        if (el.TryGetProperty("creative", out var crEl) && crEl.ValueKind == JsonValueKind.Object)
        {
            creative = new Creative
            {
                Image = GetString(crEl, "image"),
                Width = GetInt(crEl, "width"),
                Height = GetInt(crEl, "height"),
                Alt = GetString(crEl, "alt"),
                Text = GetString(crEl, "text"),
                Cta = GetString(crEl, "cta"),
            };
        }

        DateTimeOffset? start = null, end = null;
        if (el.TryGetProperty("schedule", out var schEl) && schEl.ValueKind == JsonValueKind.Object)
        {
            start = GetDateTimeOffset(schEl, "start");
            end = GetDateTimeOffset(schEl, "end");
        }

        var ga = new GaAnalytics();
        if (el.TryGetProperty("analytics", out var anEl) && anEl.ValueKind == JsonValueKind.Object &&
            anEl.TryGetProperty("ga", out var gaEl) && gaEl.ValueKind == JsonValueKind.Object)
        {
            ga = new GaAnalytics
            {
                ImpressionEvent = GetString(gaEl, "impressionEvent") ?? "ad_impression",
                ClickEvent = GetString(gaEl, "clickEvent") ?? "ad_click",
                Params = ParseParams(gaEl),
            };
        }

        return new Ad
        {
            Id = id,
            Type = ParseType(GetString(el, "type")),
            Enabled = GetBool(el, "enabled") ?? true,
            Weight = GetDouble(el, "weight") ?? 1,
            Priority = GetInt(el, "priority") ?? 0,
            ScheduleStart = start,
            ScheduleEnd = end,
            Creative = creative,
            ClickUrl = clickUrl,
            Ga = ga,
        };
    }

    private static IReadOnlyDictionary<string, object> ParseParams(JsonElement gaEl)
    {
        var dict = new Dictionary<string, object>(StringComparer.Ordinal);
        if (gaEl.TryGetProperty("params", out var pEl) && pEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in pEl.EnumerateObject())
            {
                var v = JsonValueToObject(p.Value);
                if (v != null)
                {
                    dict[p.Name] = v;
                }
            }
        }
        return dict;
    }

    private static object? JsonValueToObject(JsonElement el)
    {
        switch (el.ValueKind)
        {
            case JsonValueKind.String:
                return el.GetString();
            case JsonValueKind.Number:
                if (el.TryGetInt64(out var l))
                {
                    return l;
                }
                return el.GetDouble();
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            default:
                return null;
        }
    }

    // type を大文字小文字無視で解釈。未知は Unknown。
    private static AdType ParseType(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return AdType.Unknown;
        }
        return raw!.Trim().ToLowerInvariant() switch
        {
            "banner" => AdType.Banner,
            "square" => AdType.Square,
            "text" => AdType.Text,
            "native" => AdType.Native,
            _ => AdType.Unknown,
        };
    }

    // strategy を大文字小文字無視で解釈。未知は Single にフォールバック。
    private static SlotStrategy ParseStrategy(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return SlotStrategy.Single;
        }
        return raw!.Trim().ToLowerInvariant() switch
        {
            "single" => SlotStrategy.Single,
            "rotate" => SlotStrategy.Rotate,
            "weighted" => SlotStrategy.Weighted,
            _ => SlotStrategy.Single,
        };
    }

    private static string? GetString(JsonElement el, string name)
        => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? GetInt(JsonElement el, string name)
        => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : (int?)null;

    private static double? GetDouble(JsonElement el, string name)
        => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d : (double?)null;

    private static bool? GetBool(JsonElement el, string name)
    {
        if (el.TryGetProperty(name, out var v))
        {
            if (v.ValueKind == JsonValueKind.True) return true;
            if (v.ValueKind == JsonValueKind.False) return false;
        }
        return null;
    }

    private static DateTimeOffset? GetDateTimeOffset(JsonElement el, string name)
    {
        if (el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String)
        {
            if (v.TryGetDateTimeOffset(out var dto))
            {
                return dto;
            }
            if (DateTimeOffset.TryParse(v.GetString(), out var parsed))
            {
                return parsed;
            }
        }
        return null;
    }
}
