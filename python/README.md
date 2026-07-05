# AdFlow SDK (Python 参照実装)

AdFlow 広告プラットフォームの Python 参照 SDK。C# コア `AdFlow.Sdk` と同一の
スロット選択規則・GA4 Measurement Protocol 送信・画像 URL 解決を提供する。
標準ライブラリのみで動作（依存ゼロ）。`requests` があれば自動的に利用する。

```python
from datetime import datetime, timezone
from adflow import fetch_manifest, get_ad, resolve_image_uri, track_impression, track_click, GaConfig

manifest = fetch_manifest("https://lighfu.github.io/adflow-content/")
ad = get_ad(manifest, "winray-panel-footer", datetime.now(timezone.utc))
if ad is not None:
    image_uri = resolve_image_uri("https://lighfu.github.io/adflow-content/", ad)
    ga = GaConfig(measurement_id="G-XXXXXXX", api_secret="***", client_id=device_guid)
    track_impression(ga, ad)   # 表示時
    track_click(ga, ad)        # クリック時
```

## テスト

```
python -m unittest discover -s tests
```
