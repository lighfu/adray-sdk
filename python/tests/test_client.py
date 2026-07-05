"""AdFlow Python 参照実装のスロット選択テスト（標準ライブラリ unittest・pip 不要）。

ネットワークは使わず、ローカルのサンプル manifest で選択規則を検証する。
"""

import os
import sys
import unittest
from datetime import datetime, timezone

# リポジトリの python/ をインポートパスに追加（pip install 不要で実行するため）
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from adflow import (  # noqa: E402
    empty_manifest,
    get_ad,
    parse_manifest,
    reset_rotation,
    resolve_image_uri,
)


def sample_data() -> dict:
    # 大文字小文字混在・未知 type・disabled・期間指定を含むサンプル。
    return {
        "schemaVersion": 1,
        "generatedAt": "2026-07-05T00:00:00Z",
        "slots": {
            "single": {"strategy": "SINGLE", "adIds": ["disabled", "a", "b"]},
            "rotate": {"strategy": "Rotate", "adIds": ["a", "b"]},
            "weighted": {"strategy": "weighted", "adIds": ["a", "b"]},
            "scheduled": {"strategy": "single", "adIds": ["future", "a"]},
            "allout": {"strategy": "single", "adIds": ["disabled"]},
            "unknownStrat": {"strategy": "bogus", "adIds": ["a", "b"]},
        },
        "ads": {
            "a": {
                "id": "a",
                "type": "Banner",
                "weight": 1,
                "clickUrl": "https://example.com/a",
                "creative": {"image": "ads/a/banner.svg"},
            },
            "b": {
                "id": "b",
                "type": "SQUARE",
                "weight": 3,
                "clickUrl": "https://example.com/b",
                "creative": {"image": "ads/b/square.svg"},
            },
            "disabled": {
                "id": "disabled",
                "type": "banner",
                "enabled": False,
                "clickUrl": "https://example.com/d",
                "creative": {"image": "ads/d/x.svg"},
            },
            "future": {
                "id": "future",
                "type": "text",
                "clickUrl": "https://example.com/f",
                "schedule": {"start": "2999-01-01T00:00:00Z"},
                "creative": {"image": None, "text": "未来の広告"},
            },
            "weird": {
                "id": "weird",
                "type": "hologram",
                "clickUrl": "https://example.com/w",
                "creative": {"image": None},
            },
        },
    }


NOW = datetime(2026, 7, 5, 12, 0, 0, tzinfo=timezone.utc)


class SlotSelectionTests(unittest.TestCase):
    def setUp(self) -> None:
        self.m = parse_manifest(sample_data())
        reset_rotation()

    def test_parse_type_case_insensitive_and_unknown(self):
        self.assertEqual(self.m.ads["a"].type, "banner")
        self.assertEqual(self.m.ads["b"].type, "square")
        self.assertEqual(self.m.ads["weird"].type, "unknown")
        # 未知 strategy は single にフォールバック
        self.assertEqual(self.m.slots["unknownStrat"].strategy, "single")
        # 既定値
        self.assertTrue(self.m.ads["a"].enabled)
        self.assertEqual(self.m.ads["b"].weight, 3.0)
        self.assertEqual(self.m.ads["a"].ga.impression_event, "ad_impression")

    def test_single_skips_disabled(self):
        self.assertEqual(get_ad(self.m, "single", NOW).id, "a")

    def test_rotate_advances_and_wraps(self):
        reset_rotation("rotate")
        self.assertEqual(get_ad(self.m, "rotate", NOW).id, "a")
        self.assertEqual(get_ad(self.m, "rotate", NOW).id, "b")
        self.assertEqual(get_ad(self.m, "rotate", NOW).id, "a")
        self.assertEqual(get_ad(self.m, "rotate", NOW).id, "b")

    def test_weighted_deterministic_with_injected_rng(self):
        # 重み a=1, b=3, total=4。r = rng()*4。
        self.assertEqual(get_ad(self.m, "weighted", NOW, lambda: 0.0).id, "a")
        self.assertEqual(get_ad(self.m, "weighted", NOW, lambda: 0.2).id, "a")
        # r=1.0 は cumulative a=1 の r<1 が偽 → b
        self.assertEqual(get_ad(self.m, "weighted", NOW, lambda: 0.25).id, "b")
        self.assertEqual(get_ad(self.m, "weighted", NOW, lambda: 0.99).id, "b")

    def test_schedule_out_of_range_excluded(self):
        self.assertEqual(get_ad(self.m, "scheduled", NOW).id, "a")

    def test_all_disabled_returns_none(self):
        self.assertIsNone(get_ad(self.m, "allout", NOW))

    def test_unknown_slot_returns_none(self):
        self.assertIsNone(get_ad(self.m, "no-such-slot", NOW))

    def test_empty_manifest_returns_none(self):
        self.assertIsNone(get_ad(empty_manifest(), "single", NOW))

    def test_resolve_image_uri(self):
        self.assertEqual(
            resolve_image_uri("https://cdn.example.com/adflow-content", self.m.ads["a"]),
            "https://cdn.example.com/adflow-content/ads/a/banner.svg",
        )
        self.assertEqual(
            resolve_image_uri("https://cdn.example.com/adflow-content/", self.m.ads["b"]),
            "https://cdn.example.com/adflow-content/ads/b/square.svg",
        )
        with self.assertRaises(ValueError):
            resolve_image_uri("https://cdn.example.com/", self.m.ads["future"])

    def test_invalid_shape_is_empty(self):
        self.assertEqual(parse_manifest("これはdictではない").slots, {})
        self.assertEqual(parse_manifest(None).ads, {})


if __name__ == "__main__":
    unittest.main()
