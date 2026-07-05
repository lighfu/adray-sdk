# AdFlow SDK

AdFlow 広告プラットフォームの広告呼び出しコアライブラリ（多言語 SDK）。

## コア（AdFlow.Sdk）

UI 非依存の .NET コアライブラリ。`netstandard2.0` / `net9.0` のマルチターゲット。
広告取得・計測は **例外を投げない**（fire-and-forget、オフライン時は last-good キャッシュ→空 manifest）。

### 構成

| 型 | 役割 |
|---|---|
| `AdFlowClient` | 公開ファサード（manifest 取得・広告選択・GA 計測・画像 URL 解決） |
| `Manifest` / `Slot` / `Ad` / `Creative` / `GaAnalytics` | 配信データモデル。`Manifest.Parse(json)` で JSON からロード |
| `SlotSelector` | スロット戦略（`single` / `rotate` / `weighted`）で広告を 1 件選択（乱数源注入で決定的） |
| `IManifestSource` / `HttpManifestSource` | manifest 取得抽象と HTTP＋キャッシュ実装（TTL・オフライン対応） |
| `ManifestCache` | last-good manifest のファイルキャッシュ（破損・欠損は null で例外なし） |
| `GaClient` | GA4 Measurement Protocol 送信（失敗握り潰し） |
| `AdFlowOptions` / `GaOptions` | 構成オプション |

### 使い方

```csharp
using AdFlow.Sdk;

var options = new AdFlowOptions
{
    ContentBaseUrl = "https://lighfu.github.io/adflow-content/",
    Ga = new GaOptions
    {
        MeasurementId = "G-XXXXXXX",
        ApiSecret = "***",
        ClientId = deviceGuid, // 端末ごとの匿名 GUID
    },
};

using var client = new AdFlowClient(options);

var ad = await client.GetAdAsync("winray-panel-footer");
if (ad != null)
{
    var imageUri = client.ResolveImageUri(ad); // ContentBaseUrl + creative.image
    await client.TrackImpressionAsync(ad);
    // クリック時
    await client.TrackClickAsync(ad);
}
```

### 契約メモ

- `type`（`banner` / `square` / `text` / `native`）と `strategy`（`single` / `rotate` / `weighted`）は
  **大文字小文字を無視**して解釈。未知の `type` は `AdType.Unknown`、未知 `strategy` は `single` にフォールバック。
- manifest の未知キーは無視。不正 JSON は `Manifest.Empty`。
- `creative.image` は `ContentBaseUrl` からの相対パス（`ads/<id>/<file>`）。
- GA 鍵（`measurementId` / `apiSecret`）はホストアプリ設定が保持し、公開 content には置かない。

### ビルド / テスト

```
dotnet build AdFlow.sln
dotnet test AdFlow.sln
```

## 多言語参照実装

同一 manifest スキーマに対する fetch＋select＋GA 送信を、C# コアと同じ規則で提供する参照実装。
スロット選択規則（`single`＝先頭 enabled／`rotate`＝呼ぶたび前進／`weighted`＝乱数注入で決定的、
disabled・期間外・未知 slot は除外、対象 0 件は `null`、`type`/`strategy` は大小無視・未知は
`unknown`/`single` フォールバック）は 3 言語で一致する。

### TypeScript（`typescript/`）

`src/adflow.ts` に `fetchManifest` / `parseManifest` / `getAd` / `trackImpression` / `trackClick` /
`resolveImageUri` を実装。`AdType` / `SlotStrategy` は（型消去のため enum ではなく）文字列リテラル
union で表現する。

```ts
import { fetchManifest, getAd, resolveImageUri, trackImpression, trackClick } from "./src/adflow.ts";

const manifest = await fetchManifest("https://lighfu.github.io/adflow-content/");
const ad = getAd(manifest, "winray-panel-footer", new Date());
if (ad) {
  const imageUri = resolveImageUri("https://lighfu.github.io/adflow-content/", ad);
  const ga = { measurementId: "G-XXXXXXX", apiSecret: "***", clientId: deviceGuid };
  await trackImpression(ga, ad); // 表示時
  await trackClick(ga, ad);      // クリック時
}
```

テスト（依存ゼロ・Node 組込ランナー、型は実行時に strip される）:

```
cd typescript
node --experimental-strip-types --test src/adflow.test.ts
# もしくは: npm test
```

### Python（`python/`）

`adflow/client.py` に同等 API を実装（`fetch_manifest` / `parse_manifest` / `get_ad` /
`track_impression` / `track_click` / `resolve_image_uri`）。標準ライブラリのみで動作し、
`requests` があれば自動利用する。

```python
from datetime import datetime, timezone
from adflow import fetch_manifest, get_ad, resolve_image_uri, track_impression, track_click, GaConfig

manifest = fetch_manifest("https://lighfu.github.io/adflow-content/")
ad = get_ad(manifest, "winray-panel-footer", datetime.now(timezone.utc))
if ad is not None:
    image_uri = resolve_image_uri("https://lighfu.github.io/adflow-content/", ad)
    ga = GaConfig(measurement_id="G-XXXXXXX", api_secret="***", client_id=device_guid)
    track_impression(ga, ad)  # 表示時
    track_click(ga, ad)       # クリック時
```

テスト（pip 不要・標準ライブラリ unittest）:

```
cd python
python -m unittest discover -s tests
```
