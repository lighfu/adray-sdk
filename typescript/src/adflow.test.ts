// AdFlow TS 参照実装のスロット選択テスト（node:test / 組込ランナー）。
// ネットワークは使わず、ローカルのサンプル manifest で選択規則を検証する。

import { test } from "node:test";
import assert from "node:assert/strict";
import {
  parseManifest,
  getAd,
  resetRotation,
  resolveImageUri,
  emptyManifest,
  type Manifest,
} from "./adflow.ts";

// 大文字小文字混在・未知 type・disabled・期間指定を含むサンプル manifest。
function sampleJson(): unknown {
  return {
    schemaVersion: 1,
    generatedAt: "2026-07-05T00:00:00Z",
    slots: {
      single: { strategy: "SINGLE", adIds: ["disabled", "a", "b"] },
      rotate: { strategy: "Rotate", adIds: ["a", "b"] },
      weighted: { strategy: "weighted", adIds: ["a", "b"] },
      scheduled: { strategy: "single", adIds: ["future", "a"] },
      allout: { strategy: "single", adIds: ["disabled"] },
      unknownStrat: { strategy: "bogus", adIds: ["a", "b"] },
    },
    ads: {
      a: {
        id: "a",
        type: "Banner",
        weight: 1,
        clickUrl: "https://example.com/a",
        creative: { image: "ads/a/banner.svg" },
      },
      b: {
        id: "b",
        type: "SQUARE",
        weight: 3,
        clickUrl: "https://example.com/b",
        creative: { image: "ads/b/square.svg" },
      },
      disabled: {
        id: "disabled",
        type: "banner",
        enabled: false,
        clickUrl: "https://example.com/d",
        creative: { image: "ads/d/x.svg" },
      },
      future: {
        id: "future",
        type: "text",
        clickUrl: "https://example.com/f",
        schedule: { start: "2999-01-01T00:00:00Z" },
        creative: { image: null, text: "未来の広告" },
      },
      weird: {
        id: "weird",
        type: "hologram",
        clickUrl: "https://example.com/w",
        creative: { image: null },
      },
    },
  };
}

function sample(): Manifest {
  return parseManifest(sampleJson());
}

const NOW = new Date("2026-07-05T12:00:00Z");

test("parse: type は大文字小文字無視、未知は unknown", () => {
  const m = sample();
  assert.equal(m.ads.a!.type, "banner");
  assert.equal(m.ads.b!.type, "square");
  assert.equal(m.ads.weird!.type, "unknown");
  // 未知 strategy は single にフォールバック
  assert.equal(m.slots.unknownStrat!.strategy, "single");
  // 既定値
  assert.equal(m.ads.a!.enabled, true);
  assert.equal(m.ads.b!.weight, 3);
  assert.equal(m.ads.a!.ga.impressionEvent, "ad_impression");
});

test("single: 先頭の enabled 広告（disabled はスキップ）", () => {
  const m = sample();
  const ad = getAd(m, "single", NOW);
  assert.equal(ad?.id, "a");
});

test("rotate: 呼ぶたびに前進し循環する", () => {
  const m = sample();
  resetRotation("rotate");
  assert.equal(getAd(m, "rotate", NOW)?.id, "a");
  assert.equal(getAd(m, "rotate", NOW)?.id, "b");
  assert.equal(getAd(m, "rotate", NOW)?.id, "a");
  assert.equal(getAd(m, "rotate", NOW)?.id, "b");
});

test("weighted: rng 注入で決定的（境界値）", () => {
  const m = sample();
  // 重み a=1, b=3, total=4。r = rng()*4。
  // rng=0 → r=0 < 1 → a
  assert.equal(getAd(m, "weighted", NOW, () => 0)?.id, "a");
  // rng=0.2 → r=0.8 < 1 → a
  assert.equal(getAd(m, "weighted", NOW, () => 0.2)?.id, "a");
  // rng=0.25 → r=1.0、cumulative a=1 は r<1 が偽 → b
  assert.equal(getAd(m, "weighted", NOW, () => 0.25)?.id, "b");
  // rng=0.99 → r=3.96 < 4 → b
  assert.equal(getAd(m, "weighted", NOW, () => 0.99)?.id, "b");
});

test("schedule: 期間外（未来 start）は除外し次の対象を返す", () => {
  const m = sample();
  const ad = getAd(m, "scheduled", NOW);
  assert.equal(ad?.id, "a");
});

test("対象 0 件（全 disabled）は null", () => {
  const m = sample();
  assert.equal(getAd(m, "allout", NOW), null);
});

test("未知 slotId は null", () => {
  const m = sample();
  assert.equal(getAd(m, "no-such-slot", NOW), null);
});

test("空 manifest はどのスロットでも null", () => {
  assert.equal(getAd(emptyManifest(), "single", NOW), null);
});

test("resolveImageUri: baseUrl 正規化＋相対結合、image 無しは例外", () => {
  const m = sample();
  assert.equal(
    resolveImageUri("https://cdn.example.com/adflow-content", m.ads.a!),
    "https://cdn.example.com/adflow-content/ads/a/banner.svg"
  );
  // 末尾スラッシュありでも同じ
  assert.equal(
    resolveImageUri("https://cdn.example.com/adflow-content/", m.ads.b!),
    "https://cdn.example.com/adflow-content/ads/b/square.svg"
  );
  assert.throws(() => resolveImageUri("https://cdn.example.com/", m.ads.future!));
});

test("不正 JSON 形状は空 manifest", () => {
  assert.deepEqual(parseManifest("これはオブジェクトではない").slots, {});
  assert.deepEqual(parseManifest(null).ads, {});
});
