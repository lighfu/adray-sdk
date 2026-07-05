"""AdFlow SDK — Python 参照実装の公開 API。"""

from .client import (
    AD_TYPES,
    SLOT_STRATEGIES,
    GA_DEFAULT_ENDPOINT,
    Ad,
    Creative,
    GaAnalytics,
    GaConfig,
    Manifest,
    Slot,
    empty_manifest,
    fetch_manifest,
    get_ad,
    parse_manifest,
    parse_strategy,
    parse_type,
    reset_rotation,
    resolve_image_uri,
    track_click,
    track_impression,
)

__all__ = [
    "AD_TYPES",
    "SLOT_STRATEGIES",
    "GA_DEFAULT_ENDPOINT",
    "Ad",
    "Creative",
    "GaAnalytics",
    "GaConfig",
    "Manifest",
    "Slot",
    "empty_manifest",
    "fetch_manifest",
    "get_ad",
    "parse_manifest",
    "parse_strategy",
    "parse_type",
    "reset_rotation",
    "resolve_image_uri",
    "track_click",
    "track_impression",
]

__version__ = "1.0.0"
