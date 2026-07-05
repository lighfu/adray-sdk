// AdFlow SDK — TypeScript 参照実装
//
// C# コア (AdFlow.Sdk) と同一のスロット選択規則・GA4 Measurement Protocol 送信・
// 画像 URL 解決を提供する。広告取得・計測は例外を投げない方針（fire-and-forget）。
//
// TypeScript の enum は型消去 (type stripping) できないため、AdType / SlotStrategy は
// 文字列リテラル union で表現する（JSON 文字列とそのまま対応）。

// ===== モデル =====

/** 広告フォーマット種別。未知は "unknown"（大文字小文字は無視して解釈）。 */
export type AdType = "unknown" | "banner" | "square" | "text" | "native";

/** スロット戦略。未知は "single" にフォールバック（大文字小文字は無視）。 */
export type SlotStrategy = "single" | "rotate" | "weighted";

/** クリエイティブ（画像・寸法・テキスト等）。未指定は null。 */
export interface Creative {
  image: string | null;
  width: number | null;
  height: number | null;
  alt: string | null;
  text: string | null;
  cta: string | null;
}

/** GA4 計測設定（イベント名と付加パラメータ）。 */
export interface GaAnalytics {
  impressionEvent: string;
  clickEvent: string;
  params: Record<string, unknown>;
}

/** 広告 1 件。 */
export interface Ad {
  id: string;
  type: AdType;
  enabled: boolean;
  weight: number;
  priority: number;
  scheduleStart: Date | null;
  scheduleEnd: Date | null;
  creative: Creative;
  clickUrl: string;
  ga: GaAnalytics;
}

/** スロット定義（戦略＋対象広告 ID 列）。 */
export interface Slot {
  strategy: SlotStrategy;
  adIds: string[];
}

/** 配信インデックス。 */
export interface Manifest {
  schemaVersion: number;
  generatedAt: Date | null;
  slots: Record<string, Slot>;
  ads: Record<string, Ad>;
}

/** GA4 送信に必要なホスト側の鍵（公開 content には置かない）。 */
export interface GaConfig {
  measurementId: string;
  apiSecret: string;
  clientId: string;
  /** 既定は GA4 MP の collect エンドポイント。 */
  endpoint?: string;
}

/** 空 manifest（不正 JSON・取得失敗時のフォールバック）。 */
export function emptyManifest(): Manifest {
  return { schemaVersion: 1, generatedAt: null, slots: {}, ads: {} };
}

const GA_DEFAULT_ENDPOINT = "https://www.google-analytics.com/mp/collect";

// ===== パース（C# の ManifestJson と同一規則）=====

function toStringOrNull(v: unknown): string | null {
  return typeof v === "string" ? v : null;
}

function toIntOrNull(v: unknown): number | null {
  return typeof v === "number" && Number.isFinite(v) ? Math.trunc(v) : null;
}

function toNumberOr(v: unknown, fallback: number): number {
  return typeof v === "number" && Number.isFinite(v) ? v : fallback;
}

function toBoolOr(v: unknown, fallback: boolean): boolean {
  return typeof v === "boolean" ? v : fallback;
}

function toDateOrNull(v: unknown): Date | null {
  if (typeof v !== "string" || v.length === 0) return null;
  const t = Date.parse(v);
  return Number.isNaN(t) ? null : new Date(t);
}

/** type を大文字小文字無視で解釈。未知は "unknown"。 */
function parseType(raw: unknown): AdType {
  if (typeof raw !== "string") return "unknown";
  switch (raw.trim().toLowerCase()) {
    case "banner":
      return "banner";
    case "square":
      return "square";
    case "text":
      return "text";
    case "native":
      return "native";
    default:
      return "unknown";
  }
}

/** strategy を大文字小文字無視で解釈。未知は "single" にフォールバック。 */
function parseStrategy(raw: unknown): SlotStrategy {
  if (typeof raw !== "string") return "single";
  switch (raw.trim().toLowerCase()) {
    case "single":
      return "single";
    case "rotate":
      return "rotate";
    case "weighted":
      return "weighted";
    default:
      return "single";
  }
}

function isObject(v: unknown): v is Record<string, unknown> {
  return typeof v === "object" && v !== null && !Array.isArray(v);
}

function parseCreative(v: unknown): Creative {
  const o = isObject(v) ? v : {};
  return {
    image: toStringOrNull(o.image),
    width: toIntOrNull(o.width),
    height: toIntOrNull(o.height),
    alt: toStringOrNull(o.alt),
    text: toStringOrNull(o.text),
    cta: toStringOrNull(o.cta),
  };
}

function parseGa(v: unknown): GaAnalytics {
  const analytics = isObject(v) ? v : {};
  const ga = isObject(analytics.ga) ? analytics.ga : {};
  const params: Record<string, unknown> = {};
  if (isObject(ga.params)) {
    for (const [k, val] of Object.entries(ga.params)) {
      // 文字列・数値・真偽値のみ採用（C# の JsonValueToObject 相当）
      if (
        typeof val === "string" ||
        typeof val === "number" ||
        typeof val === "boolean"
      ) {
        params[k] = val;
      }
    }
  }
  return {
    impressionEvent: toStringOrNull(ga.impressionEvent) ?? "ad_impression",
    clickEvent: toStringOrNull(ga.clickEvent) ?? "ad_click",
    params,
  };
}

function parseAd(key: string, v: unknown): Ad | null {
  if (!isObject(v)) return null;
  const schedule = isObject(v.schedule) ? v.schedule : {};
  return {
    id: toStringOrNull(v.id) ?? key,
    type: parseType(v.type),
    enabled: toBoolOr(v.enabled, true),
    weight: toNumberOr(v.weight, 1),
    priority: toIntOrNull(v.priority) ?? 0,
    scheduleStart: toDateOrNull(schedule.start),
    scheduleEnd: toDateOrNull(schedule.end),
    creative: parseCreative(v.creative),
    clickUrl: toStringOrNull(v.clickUrl) ?? "",
    ga: parseGa(v.analytics),
  };
}

function parseSlot(v: unknown): Slot {
  const o = isObject(v) ? v : {};
  const adIds: string[] = [];
  if (Array.isArray(o.adIds)) {
    for (const item of o.adIds) {
      if (typeof item === "string") adIds.push(item);
    }
  }
  return { strategy: parseStrategy(o.strategy), adIds };
}

/**
 * パース済み JSON 値（オブジェクト）から Manifest を構築する。
 * 未知キーは無視。不正な形なら空 manifest。
 */
export function parseManifest(json: unknown): Manifest {
  if (!isObject(json)) return emptyManifest();

  const slots: Record<string, Slot> = {};
  if (isObject(json.slots)) {
    for (const [name, sv] of Object.entries(json.slots)) {
      slots[name] = parseSlot(sv);
    }
  }

  const ads: Record<string, Ad> = {};
  if (isObject(json.ads)) {
    for (const [name, av] of Object.entries(json.ads)) {
      const ad = parseAd(name, av);
      if (ad) ads[name] = ad;
    }
  }

  return {
    schemaVersion: toIntOrNull(json.schemaVersion) ?? 1,
    generatedAt: toDateOrNull(json.generatedAt),
    slots,
    ads,
  };
}

// ===== 取得 =====

function normalizeBaseUrl(url: string): string {
  if (!url || url.trim().length === 0) return "/";
  return url.endsWith("/") ? url : url + "/";
}

/**
 * ContentBaseUrl から manifest.json を取得して Manifest を返す。
 * 失敗（ネットワーク例外・非 2xx・不正 JSON）は例外を投げず空 manifest を返す。
 */
export async function fetchManifest(baseUrl: string): Promise<Manifest> {
  try {
    const uri = normalizeBaseUrl(baseUrl) + "manifest.json";
    const resp = await fetch(uri);
    if (!resp.ok) return emptyManifest();
    const json: unknown = await resp.json();
    return parseManifest(json);
  } catch {
    return emptyManifest();
  }
}

// ===== スロット選択（C# の SlotSelector と同一）=====

/** rotate 用に slotId ごとの前進インデックスを保持する（同一プロセス内）。 */
const rotateCounters = new Map<string, number>();

/** テスト等でローテーション状態をリセットする。slotId 省略で全消去。 */
export function resetRotation(slotId?: string): void {
  if (slotId === undefined) rotateCounters.clear();
  else rotateCounters.delete(slotId);
}

function isEligible(ad: Ad, now: Date): boolean {
  if (!ad.enabled) return false;
  const t = now.getTime();
  if (ad.scheduleStart && t < ad.scheduleStart.getTime()) return false;
  if (ad.scheduleEnd && t > ad.scheduleEnd.getTime()) return false;
  return true;
}

function selectWeighted(eligible: Ad[], rng: () => number): Ad {
  let total = 0;
  for (const ad of eligible) total += Math.max(0, ad.weight);
  // 全て重み 0 なら先頭にフォールバック
  if (total <= 0) return eligible[0]!;

  const r = rng() * total;
  let cumulative = 0;
  for (const ad of eligible) {
    cumulative += Math.max(0, ad.weight);
    if (r < cumulative) return ad;
  }
  // 浮動小数の丸めで漏れた場合は末尾
  return eligible[eligible.length - 1]!;
}

/**
 * スロット戦略に従って広告を 1 件選択する。
 * slot が無い・対象 0 件なら null。enabled かつ schedule 有効(now) の広告のみ対象。
 * rotate は呼ぶたびに前進（slotId ごとにインデックスを保持）。
 * weighted は rng（[0,1) を返す）を注入すると決定的。既定は Math.random。
 */
export function getAd(
  manifest: Manifest,
  slotId: string,
  now: Date,
  rng: () => number = Math.random
): Ad | null {
  if (!manifest || slotId == null) return null;
  const slot = manifest.slots[slotId];
  if (!slot) return null;

  const eligible: Ad[] = [];
  for (const adId of slot.adIds) {
    const ad = manifest.ads[adId];
    if (ad && isEligible(ad, now)) eligible.push(ad);
  }
  if (eligible.length === 0) return null;

  switch (slot.strategy) {
    case "rotate": {
      const idx = rotateCounters.get(slotId) ?? 0;
      const chosen = eligible[idx % eligible.length]!;
      rotateCounters.set(slotId, idx + 1);
      return chosen;
    }
    case "weighted":
      return selectWeighted(eligible, rng);
    default: // single
      return eligible[0]!;
  }
}

// ===== 画像 URL 解決 =====

/**
 * ContentBaseUrl（末尾 / 正規化）と creative.image を結合した絶対 URL を返す。
 * image が無ければ例外（呼び側が type で回避する想定）。
 */
export function resolveImageUri(baseUrl: string, ad: Ad): string {
  if (!ad.creative.image) {
    throw new Error(
      `広告 '${ad.id}' は creative.image を持たないため画像 URL を解決できません。`
    );
  }
  return new URL(ad.creative.image, normalizeBaseUrl(baseUrl)).toString();
}

// ===== GA4 Measurement Protocol 送信 =====

async function gaSend(
  ga: GaConfig,
  eventName: string,
  params: Record<string, unknown>
): Promise<void> {
  try {
    const endpoint = ga.endpoint ?? GA_DEFAULT_ENDPOINT;
    const sep = endpoint.includes("?") ? "&" : "?";
    const url =
      endpoint +
      sep +
      "measurement_id=" +
      encodeURIComponent(ga.measurementId) +
      "&api_secret=" +
      encodeURIComponent(ga.apiSecret);
    const body = JSON.stringify({
      client_id: ga.clientId,
      events: [{ name: eventName, params: params ?? {} }],
    });
    await fetch(url, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body,
    });
    // 非成功ステータスも黙って無視（計測は fire-and-forget）
  } catch {
    // ネットワーク例外・タイムアウト等を全て握り潰す
  }
}

/** インプレッションを計測する（ad.ga.impressionEvent と params を送信）。失敗握り潰し。 */
export function trackImpression(ga: GaConfig, ad: Ad): Promise<void> {
  return gaSend(ga, ad.ga.impressionEvent, ad.ga.params);
}

/** クリックを計測する（ad.ga.clickEvent と params を送信）。失敗握り潰し。 */
export function trackClick(ga: GaConfig, ad: Ad): Promise<void> {
  return gaSend(ga, ad.ga.clickEvent, ad.ga.params);
}
