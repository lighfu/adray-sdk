using System;
using AdFlow.Sdk;
using Xunit;

namespace AdFlow.Sdk.Tests;

/// <summary>Manifest.Parse の JSON パース挙動を検証する。</summary>
public class ManifestParseTests
{
    private const string SampleJson = """
    {
      "schemaVersion": 1,
      "generatedAt": "2026-07-05T00:00:00Z",
      "unknownTopLevel": "ignored",
      "slots": {
        "winray-panel-footer": {
          "strategy": "ROTATE",
          "adIds": ["banner-1", "banner-2"],
          "extra": "ignored"
        }
      },
      "ads": {
        "banner-1": {
          "id": "banner-1",
          "type": "Banner",
          "enabled": true,
          "weight": 2.5,
          "priority": 3,
          "schedule": { "start": "2026-01-01T00:00:00Z", "end": "2026-12-31T00:00:00Z" },
          "creative": {
            "image": "ads/banner-1/banner.svg",
            "width": 728,
            "height": 90,
            "alt": "サンプル",
            "text": null,
            "cta": "詳しく"
          },
          "clickUrl": "https://example.com/",
          "analytics": {
            "ga": {
              "impressionEvent": "imp_evt",
              "clickEvent": "clk_evt",
              "params": { "campaign": "summer", "n": 5 }
            }
          },
          "futureField": "ignored"
        },
        "banner-2": {
          "id": "banner-2",
          "type": "spaceship",
          "clickUrl": "https://example.org/",
          "creative": {}
        }
      }
    }
    """;

    [Fact]
    public void Parse_基本フィールドを読み取る()
    {
        var m = Manifest.Parse(SampleJson);

        Assert.Equal(1, m.SchemaVersion);
        Assert.Equal(DateTimeOffset.Parse("2026-07-05T00:00:00Z"), m.GeneratedAt);
        Assert.True(m.Slots.ContainsKey("winray-panel-footer"));
        Assert.True(m.Ads.ContainsKey("banner-1"));
    }

    [Fact]
    public void Parse_slot戦略は大小無視でRotate()
    {
        var m = Manifest.Parse(SampleJson);
        var slot = m.Slots["winray-panel-footer"];
        Assert.Equal(SlotStrategy.Rotate, slot.Strategy);
        Assert.Equal(new[] { "banner-1", "banner-2" }, slot.AdIds);
    }

    [Fact]
    public void Parse_type大小無視でBanner()
    {
        var m = Manifest.Parse(SampleJson);
        Assert.Equal(AdType.Banner, m.Ads["banner-1"].Type);
    }

    [Fact]
    public void Parse_未知typeはUnknown()
    {
        var m = Manifest.Parse(SampleJson);
        Assert.Equal(AdType.Unknown, m.Ads["banner-2"].Type);
    }

    [Fact]
    public void Parse_広告の詳細フィールド()
    {
        var ad = Manifest.Parse(SampleJson).Ads["banner-1"];
        Assert.Equal("banner-1", ad.Id);
        Assert.True(ad.Enabled);
        Assert.Equal(2.5, ad.Weight);
        Assert.Equal(3, ad.Priority);
        Assert.Equal(DateTimeOffset.Parse("2026-01-01T00:00:00Z"), ad.ScheduleStart);
        Assert.Equal(DateTimeOffset.Parse("2026-12-31T00:00:00Z"), ad.ScheduleEnd);
        Assert.Equal("ads/banner-1/banner.svg", ad.Creative.Image);
        Assert.Equal(728, ad.Creative.Width);
        Assert.Equal(90, ad.Creative.Height);
        Assert.Equal("サンプル", ad.Creative.Alt);
        Assert.Equal("詳しく", ad.Creative.Cta);
        Assert.Equal("https://example.com/", ad.ClickUrl);
    }

    [Fact]
    public void Parse_GAアナリティクス既定と上書き()
    {
        var m = Manifest.Parse(SampleJson);
        var ad1 = m.Ads["banner-1"];
        Assert.Equal("imp_evt", ad1.Ga.ImpressionEvent);
        Assert.Equal("clk_evt", ad1.Ga.ClickEvent);
        Assert.Equal("summer", Assert.Contains("campaign", ad1.Ga.Params));

        // GA 未指定は既定イベント名
        var ad2 = m.Ads["banner-2"];
        Assert.Equal("ad_impression", ad2.Ga.ImpressionEvent);
        Assert.Equal("ad_click", ad2.Ga.ClickEvent);
    }

    [Fact]
    public void Parse_enabled既定はtrue_weight既定は1()
    {
        var ad = Manifest.Parse(SampleJson).Ads["banner-2"];
        Assert.True(ad.Enabled);
        Assert.Equal(1d, ad.Weight);
    }

    [Fact]
    public void Parse_空や不正jsonでEmpty相当()
    {
        // 空 JSON でも例外を投げず既定 Manifest を返す
        var m = Manifest.Parse("{}");
        Assert.Empty(m.Slots);
        Assert.Empty(m.Ads);
    }
}
