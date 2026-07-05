using System;
using System.Collections.Generic;
using AdFlow.Sdk;
using Xunit;

namespace AdFlow.Sdk.Tests;

/// <summary>SlotSelector のスロット戦略・除外・境界を検証する。</summary>
public class SlotSelectorTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-07-05T12:00:00Z");

    private static Ad MakeAd(string id, bool enabled = true, double weight = 1,
        DateTimeOffset? start = null, DateTimeOffset? end = null)
        => new()
        {
            Id = id,
            ClickUrl = "https://example.com/" + id,
            Enabled = enabled,
            Weight = weight,
            ScheduleStart = start,
            ScheduleEnd = end,
        };

    private static Manifest MakeManifest(SlotStrategy strategy, IEnumerable<string> adIds, params Ad[] ads)
    {
        var adDict = new Dictionary<string, Ad>();
        foreach (var a in ads) adDict[a.Id] = a;
        return new Manifest
        {
            Slots = new Dictionary<string, Slot>
            {
                ["s"] = new Slot { Strategy = strategy, AdIds = new List<string>(adIds) },
            },
            Ads = adDict,
        };
    }

    [Fact]
    public void Single_先頭のeligible広告を返す()
    {
        var m = MakeManifest(SlotStrategy.Single, new[] { "a", "b" }, MakeAd("a"), MakeAd("b"));
        var sel = new SlotSelector();
        Assert.Equal("a", sel.Select(m, "s", Now)!.Id);
    }

    [Fact]
    public void Single_disabledな先頭は飛ばす()
    {
        var m = MakeManifest(SlotStrategy.Single, new[] { "a", "b" },
            MakeAd("a", enabled: false), MakeAd("b"));
        var sel = new SlotSelector();
        Assert.Equal("b", sel.Select(m, "s", Now)!.Id);
    }

    [Fact]
    public void Rotate_呼ぶたびに前進して循環する()
    {
        var m = MakeManifest(SlotStrategy.Rotate, new[] { "a", "b" }, MakeAd("a"), MakeAd("b"));
        var sel = new SlotSelector();
        Assert.Equal("a", sel.Select(m, "s", Now)!.Id);
        Assert.Equal("b", sel.Select(m, "s", Now)!.Id);
        Assert.Equal("a", sel.Select(m, "s", Now)!.Id);
        Assert.Equal("b", sel.Select(m, "s", Now)!.Id);
    }

    [Fact]
    public void Weighted_注入乱数で決定的に選ぶ()
    {
        // weight a=1, b=3, 合計 4
        var m = MakeManifest(SlotStrategy.Weighted, new[] { "a", "b" },
            MakeAd("a", weight: 1), MakeAd("b", weight: 3));

        // r=0.0 → 累積 a(1.0) の範囲 → a（境界＝先頭の重み）
        Assert.Equal("a", new SlotSelector(() => 0.0).Select(m, "s", Now)!.Id);
        // r=0.9*4=3.6 → a(1.0) を超え b(4.0) の範囲 → b
        Assert.Equal("b", new SlotSelector(() => 0.9).Select(m, "s", Now)!.Id);
        // r=0.2*4=0.8 → a の範囲 → a
        Assert.Equal("a", new SlotSelector(() => 0.2).Select(m, "s", Now)!.Id);
    }

    [Fact]
    public void 期間外の広告は除外される()
    {
        var future = MakeAd("a", start: Now.AddDays(1));       // まだ開始前
        var past = MakeAd("b", end: Now.AddDays(-1));          // 既に終了
        var live = MakeAd("c");
        var m = MakeManifest(SlotStrategy.Single, new[] { "a", "b", "c" }, future, past, live);
        var sel = new SlotSelector();
        Assert.Equal("c", sel.Select(m, "s", Now)!.Id);
    }

    [Fact]
    public void 対象0件はnull()
    {
        var m = MakeManifest(SlotStrategy.Single, new[] { "a" }, MakeAd("a", enabled: false));
        Assert.Null(new SlotSelector().Select(m, "s", Now));
    }

    [Fact]
    public void 未知slotIdはnull()
    {
        var m = MakeManifest(SlotStrategy.Single, new[] { "a" }, MakeAd("a"));
        Assert.Null(new SlotSelector().Select(m, "unknown", Now));
    }

    [Fact]
    public void adIdが広告集合に無ければ除外()
    {
        var m = MakeManifest(SlotStrategy.Single, new[] { "missing", "a" }, MakeAd("a"));
        Assert.Equal("a", new SlotSelector().Select(m, "s", Now)!.Id);
    }
}
