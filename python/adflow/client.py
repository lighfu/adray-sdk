"""AdFlow SDK — Python 参照実装。

C# コア (AdFlow.Sdk) と同一のスロット選択規則・GA4 Measurement Protocol 送信・
画像 URL 解決を提供する。広告取得・計測は例外を投げない方針（fire-and-forget）。

HTTP は requests があれば利用し、無ければ標準ライブラリ urllib で依存ゼロに動く。
"""

from __future__ import annotations

import json as _json
import random
from dataclasses import dataclass, field
from datetime import datetime, timezone
from typing import Any, Callable, Optional
from urllib.parse import quote, urljoin

# requests があれば使い、無ければ urllib にフォールバック（依存ゼロ）
try:  # pragma: no cover - 環境依存
    import requests as _requests  # type: ignore
except Exception:  # pragma: no cover
    _requests = None

import urllib.request as _urllib_request

# 広告フォーマット種別（未知は "unknown"）／スロット戦略（未知は "single"）。
# C# の enum に相当するが、Python では正規化済みの小文字文字列で表現する。
AD_TYPES = ("banner", "square", "text", "native")
SLOT_STRATEGIES = ("single", "rotate", "weighted")

GA_DEFAULT_ENDPOINT = "https://www.google-analytics.com/mp/collect"


# ===== モデル =====

@dataclass
class Creative:
    image: Optional[str] = None
    width: Optional[int] = None
    height: Optional[int] = None
    alt: Optional[str] = None
    text: Optional[str] = None
    cta: Optional[str] = None


@dataclass
class GaAnalytics:
    impression_event: str = "ad_impression"
    click_event: str = "ad_click"
    params: dict[str, Any] = field(default_factory=dict)


@dataclass
class Ad:
    id: str
    type: str = "unknown"
    enabled: bool = True
    weight: float = 1.0
    priority: int = 0
    schedule_start: Optional[datetime] = None
    schedule_end: Optional[datetime] = None
    creative: Creative = field(default_factory=Creative)
    click_url: str = ""
    ga: GaAnalytics = field(default_factory=GaAnalytics)


@dataclass
class Slot:
    strategy: str = "single"
    ad_ids: list[str] = field(default_factory=list)


@dataclass
class Manifest:
    schema_version: int = 1
    generated_at: Optional[datetime] = None
    slots: dict[str, Slot] = field(default_factory=dict)
    ads: dict[str, Ad] = field(default_factory=dict)


@dataclass
class GaConfig:
    """GA4 送信に必要なホスト側の鍵（公開 content には置かない）。"""

    measurement_id: str
    api_secret: str
    client_id: str
    endpoint: str = GA_DEFAULT_ENDPOINT


def empty_manifest() -> Manifest:
    """空 manifest（不正 JSON・取得失敗時のフォールバック）。"""
    return Manifest()


# ===== パース（C# の ManifestJson と同一規則）=====

def _as_str(v: Any) -> Optional[str]:
    return v if isinstance(v, str) else None


def _as_int(v: Any) -> Optional[int]:
    # bool は int のサブクラスなので除外する
    if isinstance(v, bool):
        return None
    if isinstance(v, int):
        return v
    if isinstance(v, float):
        return int(v)
    return None


def _as_number(v: Any, fallback: float) -> float:
    if isinstance(v, bool):
        return fallback
    if isinstance(v, (int, float)):
        return float(v)
    return fallback


def _as_bool(v: Any, fallback: bool) -> bool:
    return v if isinstance(v, bool) else fallback


def _as_datetime(v: Any) -> Optional[datetime]:
    if not isinstance(v, str) or not v:
        return None
    s = v.strip()
    if s.endswith("Z"):
        s = s[:-1] + "+00:00"
    try:
        dt = datetime.fromisoformat(s)
    except ValueError:
        return None
    # naive は UTC とみなして aware 化（比較時の齟齬を避ける）
    if dt.tzinfo is None:
        dt = dt.replace(tzinfo=timezone.utc)
    return dt


def parse_type(raw: Any) -> str:
    """type を大文字小文字無視で解釈。未知は "unknown"。"""
    if not isinstance(raw, str):
        return "unknown"
    key = raw.strip().lower()
    return key if key in AD_TYPES else "unknown"


def parse_strategy(raw: Any) -> str:
    """strategy を大文字小文字無視で解釈。未知は "single" にフォールバック。"""
    if not isinstance(raw, str):
        return "single"
    key = raw.strip().lower()
    return key if key in SLOT_STRATEGIES else "single"


def _parse_creative(v: Any) -> Creative:
    o = v if isinstance(v, dict) else {}
    return Creative(
        image=_as_str(o.get("image")),
        width=_as_int(o.get("width")),
        height=_as_int(o.get("height")),
        alt=_as_str(o.get("alt")),
        text=_as_str(o.get("text")),
        cta=_as_str(o.get("cta")),
    )


def _parse_ga(analytics: Any) -> GaAnalytics:
    an = analytics if isinstance(analytics, dict) else {}
    ga = an.get("ga") if isinstance(an.get("ga"), dict) else {}
    params: dict[str, Any] = {}
    raw_params = ga.get("params")
    if isinstance(raw_params, dict):
        for k, val in raw_params.items():
            # 文字列・数値・真偽値のみ採用（C# の JsonValueToObject 相当）
            if isinstance(val, (str, int, float, bool)):
                params[k] = val
    return GaAnalytics(
        impression_event=_as_str(ga.get("impressionEvent")) or "ad_impression",
        click_event=_as_str(ga.get("clickEvent")) or "ad_click",
        params=params,
    )


def _parse_ad(key: str, v: Any) -> Optional[Ad]:
    if not isinstance(v, dict):
        return None
    schedule = v.get("schedule") if isinstance(v.get("schedule"), dict) else {}
    return Ad(
        id=_as_str(v.get("id")) or key,
        type=parse_type(v.get("type")),
        enabled=_as_bool(v.get("enabled"), True),
        weight=_as_number(v.get("weight"), 1.0),
        priority=_as_int(v.get("priority")) or 0,
        schedule_start=_as_datetime(schedule.get("start")),
        schedule_end=_as_datetime(schedule.get("end")),
        creative=_parse_creative(v.get("creative")),
        click_url=_as_str(v.get("clickUrl")) or "",
        ga=_parse_ga(v.get("analytics")),
    )


def _parse_slot(v: Any) -> Slot:
    o = v if isinstance(v, dict) else {}
    ad_ids = [x for x in o.get("adIds", []) if isinstance(x, str)] if isinstance(o.get("adIds"), list) else []
    return Slot(strategy=parse_strategy(o.get("strategy")), ad_ids=ad_ids)


def parse_manifest(data: Any) -> Manifest:
    """パース済み JSON 値（dict）から Manifest を構築する。

    未知キーは無視。不正な形なら空 manifest。
    """
    if not isinstance(data, dict):
        return empty_manifest()

    slots: dict[str, Slot] = {}
    if isinstance(data.get("slots"), dict):
        for name, sv in data["slots"].items():
            slots[name] = _parse_slot(sv)

    ads: dict[str, Ad] = {}
    if isinstance(data.get("ads"), dict):
        for name, av in data["ads"].items():
            ad = _parse_ad(name, av)
            if ad is not None:
                ads[name] = ad

    return Manifest(
        schema_version=_as_int(data.get("schemaVersion")) or 1,
        generated_at=_as_datetime(data.get("generatedAt")),
        slots=slots,
        ads=ads,
    )


# ===== 取得 =====

def _normalize_base_url(url: str) -> str:
    if not url or not url.strip():
        return "/"
    return url if url.endswith("/") else url + "/"


def fetch_manifest(base_url: str, timeout: float = 10.0) -> Manifest:
    """ContentBaseUrl から manifest.json を取得して Manifest を返す。

    失敗（ネットワーク例外・非 2xx・不正 JSON）は例外を投げず空 manifest を返す。
    """
    uri = _normalize_base_url(base_url) + "manifest.json"
    try:
        if _requests is not None:  # pragma: no cover - 環境依存
            resp = _requests.get(uri, timeout=timeout)
            if not resp.ok:
                return empty_manifest()
            return parse_manifest(resp.json())
        req = _urllib_request.Request(uri, headers={"Accept": "application/json"})
        with _urllib_request.urlopen(req, timeout=timeout) as r:  # nosec B310
            if r.status // 100 != 2:
                return empty_manifest()
            body = r.read().decode("utf-8")
        return parse_manifest(_json.loads(body))
    except Exception:
        return empty_manifest()


# ===== スロット選択（C# の SlotSelector と同一）=====

# rotate 用に slot_id ごとの前進インデックスを保持する（同一プロセス内）。
_rotate_counters: dict[str, int] = {}


def reset_rotation(slot_id: Optional[str] = None) -> None:
    """テスト等でローテーション状態をリセットする。slot_id 省略で全消去。"""
    if slot_id is None:
        _rotate_counters.clear()
    else:
        _rotate_counters.pop(slot_id, None)


def _is_eligible(ad: Ad, now: datetime) -> bool:
    if not ad.enabled:
        return False
    if ad.schedule_start is not None and now < ad.schedule_start:
        return False
    if ad.schedule_end is not None and now > ad.schedule_end:
        return False
    return True


def _select_weighted(eligible: list[Ad], rng: Callable[[], float]) -> Ad:
    total = sum(max(0.0, ad.weight) for ad in eligible)
    # 全て重み 0 なら先頭にフォールバック
    if total <= 0:
        return eligible[0]
    r = rng() * total
    cumulative = 0.0
    for ad in eligible:
        cumulative += max(0.0, ad.weight)
        if r < cumulative:
            return ad
    # 浮動小数の丸めで漏れた場合は末尾
    return eligible[-1]


def get_ad(
    manifest: Manifest,
    slot_id: str,
    now: datetime,
    rng: Optional[Callable[[], float]] = None,
) -> Optional[Ad]:
    """スロット戦略に従って広告を 1 件選択する。

    slot が無い・対象 0 件なら None。enabled かつ schedule 有効(now) の広告のみ対象。
    rotate は呼ぶたびに前進（slot_id ごとにインデックスを保持）。
    weighted は rng（[0,1) を返す）を注入すると決定的。既定は random.random。
    """
    if manifest is None or slot_id is None:
        return None
    slot = manifest.slots.get(slot_id)
    if slot is None:
        return None

    eligible = [
        manifest.ads[ad_id]
        for ad_id in slot.ad_ids
        if ad_id in manifest.ads and _is_eligible(manifest.ads[ad_id], now)
    ]
    if not eligible:
        return None

    if slot.strategy == "rotate":
        idx = _rotate_counters.get(slot_id, 0)
        chosen = eligible[idx % len(eligible)]
        _rotate_counters[slot_id] = idx + 1
        return chosen
    if slot.strategy == "weighted":
        return _select_weighted(eligible, rng or random.random)
    return eligible[0]  # single


# ===== 画像 URL 解決 =====

def resolve_image_uri(base_url: str, ad: Ad) -> str:
    """ContentBaseUrl（末尾 / 正規化）と creative.image を結合した絶対 URL を返す。

    image が無ければ例外（呼び側が type で回避する想定）。
    """
    if not ad.creative.image:
        raise ValueError(
            f"広告 '{ad.id}' は creative.image を持たないため画像 URL を解決できません。"
        )
    return urljoin(_normalize_base_url(base_url), ad.creative.image)


# ===== GA4 Measurement Protocol 送信 =====

def _ga_send(ga: GaConfig, event_name: str, params: dict[str, Any], timeout: float = 10.0) -> None:
    try:
        endpoint = ga.endpoint or GA_DEFAULT_ENDPOINT
        sep = "&" if "?" in endpoint else "?"
        url = (
            endpoint
            + sep
            + "measurement_id="
            + quote(ga.measurement_id, safe="")
            + "&api_secret="
            + quote(ga.api_secret, safe="")
        )
        body = _json.dumps(
            {
                "client_id": ga.client_id,
                "events": [{"name": event_name, "params": params or {}}],
            }
        ).encode("utf-8")

        if _requests is not None:  # pragma: no cover - 環境依存
            _requests.post(
                url, data=body, headers={"Content-Type": "application/json"}, timeout=timeout
            )
            return
        req = _urllib_request.Request(
            url, data=body, headers={"Content-Type": "application/json"}, method="POST"
        )
        with _urllib_request.urlopen(req, timeout=timeout):  # nosec B310
            pass
        # 非成功ステータスも黙って無視（計測は fire-and-forget）
    except Exception:
        # ネットワーク例外・タイムアウト等を全て握り潰す
        pass


def track_impression(ga: GaConfig, ad: Ad) -> None:
    """インプレッションを計測する（ad.ga.impression_event と params を送信）。失敗握り潰し。"""
    _ga_send(ga, ad.ga.impression_event, ad.ga.params)


def track_click(ga: GaConfig, ad: Ad) -> None:
    """クリックを計測する（ad.ga.click_event と params を送信）。失敗握り潰し。"""
    _ga_send(ga, ad.ga.click_event, ad.ga.params)
