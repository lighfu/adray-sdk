using System;
using System.Collections.Generic;

namespace AdFlow.Sdk;

/// <summary>
/// スロット戦略に従って Manifest から広告を 1 件選択する。純粋・決定的（乱数源は注入可能）。
/// rotate はインスタンス内で slotId ごとのインデックスを保持する。
/// </summary>
public sealed class SlotSelector
{
    private readonly Func<double> _random;
    private readonly Dictionary<string, int> _rotateIndex = new(StringComparer.Ordinal);

    /// <param name="random">[0,1) を返す乱数源。null なら既定の共有乱数。</param>
    public SlotSelector(Func<double>? random = null)
    {
        _random = random ?? DefaultNextDouble;
    }

#if NET6_0_OR_GREATER
    private static double DefaultNextDouble() => Random.Shared.NextDouble();
#else
    // netstandard2.0 には Random.Shared が無いためスレッドローカルの Random で代替する
    [ThreadStatic]
    private static Random? _threadRandom;

    private static double DefaultNextDouble()
    {
        _threadRandom ??= new Random(unchecked(Environment.TickCount * 31 + Environment.CurrentManagedThreadId));
        return _threadRandom.NextDouble();
    }
#endif

    /// <summary>
    /// slot が存在しない・対象 0 件なら null。enabled かつ schedule 有効(now)の広告のみ対象。
    /// </summary>
    public Ad? Select(Manifest manifest, string slotId, DateTimeOffset now)
    {
        if (manifest == null || slotId == null)
        {
            return null;
        }
        if (!manifest.Slots.TryGetValue(slotId, out var slot))
        {
            return null;
        }

        // 対象広告（enabled かつ期間内かつ広告集合に存在）を adIds の順で収集
        var eligible = new List<Ad>();
        foreach (var adId in slot.AdIds)
        {
            if (manifest.Ads.TryGetValue(adId, out var ad) && IsEligible(ad, now))
            {
                eligible.Add(ad);
            }
        }

        if (eligible.Count == 0)
        {
            return null;
        }

        return slot.Strategy switch
        {
            SlotStrategy.Rotate => SelectRotate(slotId, eligible),
            SlotStrategy.Weighted => SelectWeighted(eligible),
            _ => eligible[0], // Single
        };
    }

    private static bool IsEligible(Ad ad, DateTimeOffset now)
    {
        if (!ad.Enabled)
        {
            return false;
        }
        if (ad.ScheduleStart.HasValue && now < ad.ScheduleStart.Value)
        {
            return false;
        }
        if (ad.ScheduleEnd.HasValue && now > ad.ScheduleEnd.Value)
        {
            return false;
        }
        return true;
    }

    private Ad SelectRotate(string slotId, List<Ad> eligible)
    {
        _rotateIndex.TryGetValue(slotId, out var idx);
        var chosen = eligible[idx % eligible.Count];
        _rotateIndex[slotId] = idx + 1;
        return chosen;
    }

    private Ad SelectWeighted(List<Ad> eligible)
    {
        double total = 0;
        foreach (var ad in eligible)
        {
            total += Math.Max(0, ad.Weight);
        }

        // 全て重み 0 なら先頭にフォールバック
        if (total <= 0)
        {
            return eligible[0];
        }

        var r = _random() * total;
        double cumulative = 0;
        foreach (var ad in eligible)
        {
            cumulative += Math.Max(0, ad.Weight);
            if (r < cumulative)
            {
                return ad;
            }
        }

        // 浮動小数の丸めで漏れた場合は末尾
        return eligible[eligible.Count - 1];
    }
}
