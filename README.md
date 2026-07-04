# AdRay SDK

AdRay 広告プラットフォームの広告呼び出しコアライブラリ（多言語 SDK）。

## コア（AdRay.Sdk）

UI 非依存の .NET コアライブラリ。`netstandard2.0` / `net9.0` のマルチターゲット。
広告取得・計測は **例外を投げない**（fire-and-forget、オフライン時は last-good キャッシュ→空 manifest）。

### 構成

| 型 | 役割 |
|---|---|
| `AdRayClient` | 公開ファサード（manifest 取得・広告選択・GA 計測・画像 URL 解決） |
| `Manifest` / `Slot` / `Ad` / `Creative` / `GaAnalytics` | 配信データモデル。`Manifest.Parse(json)` で JSON からロード |
| `SlotSelector` | スロット戦略（`single` / `rotate` / `weighted`）で広告を 1 件選択（乱数源注入で決定的） |
| `IManifestSource` / `HttpManifestSource` | manifest 取得抽象と HTTP＋キャッシュ実装（TTL・オフライン対応） |
| `ManifestCache` | last-good manifest のファイルキャッシュ（破損・欠損は null で例外なし） |
| `GaClient` | GA4 Measurement Protocol 送信（失敗握り潰し） |
| `AdRayOptions` / `GaOptions` | 構成オプション |

### 使い方

```csharp
using AdRay.Sdk;

var options = new AdRayOptions
{
    ContentBaseUrl = "https://lighfu.github.io/adray-content/",
    Ga = new GaOptions
    {
        MeasurementId = "G-XXXXXXX",
        ApiSecret = "***",
        ClientId = deviceGuid, // 端末ごとの匿名 GUID
    },
};

using var client = new AdRayClient(options);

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
dotnet build AdRay.sln
dotnet test AdRay.sln
```
