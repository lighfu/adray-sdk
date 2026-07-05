using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AdFlow.Sdk;

namespace AdFlow.Wpf;

/// <summary>
/// 広告を表示する Lookless コントロール。
/// <para>
/// <see cref="SlotId"/> と <see cref="Client"/> が揃うと <see cref="AdFlowClient.GetAdAsync"/> で
/// 広告を取得し <see cref="Ad"/> に設定する。<see cref="Ad"/> の <c>type</c> に応じて
/// 画像／テキスト／ネイティブの見た目を切り替える。表示確定でインプレッションを 1 回計測し、
/// クリックで既定ブラウザに <c>clickUrl</c> を開いてクリックを計測する。
/// <see cref="Ad"/> が null のときは自身を折り畳む（Collapsed）。
/// </para>
/// </summary>
[TemplatePart(Name = PartRoot, Type = typeof(FrameworkElement))]
[TemplatePart(Name = PartImage, Type = typeof(Image))]
[TemplatePart(Name = PartPlaceholder, Type = typeof(FrameworkElement))]
[TemplatePart(Name = PartTextPanel, Type = typeof(FrameworkElement))]
[TemplatePart(Name = PartCta, Type = typeof(System.Windows.Controls.Primitives.ButtonBase))]
public sealed class AdView : Control
{
    private const string PartRoot = "PART_Root";
    private const string PartImage = "PART_Image";
    private const string PartPlaceholder = "PART_Placeholder";
    private const string PartTextPanel = "PART_TextPanel";
    private const string PartCta = "PART_Cta";

    private FrameworkElement? _root;
    private Image? _image;
    private FrameworkElement? _placeholder;
    private FrameworkElement? _textPanel;
    private System.Windows.Controls.Primitives.ButtonBase? _cta;

    // 同一広告のインプレッション二重計測を防ぐためのキー。
    private string? _impressedAdId;
    // 現在進行中の広告取得／画像取得を打ち切るためのトークン。
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _imageCts;

    static AdView()
    {
        // Generic.xaml の既定スタイルを適用する。
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(AdView),
            new FrameworkPropertyMetadata(typeof(AdView)));
    }

    public AdView()
    {
        // 広告未設定の初期状態は折り畳む。
        Visibility = Visibility.Collapsed;
        IsVisibleChanged += OnIsVisibleChanged;
    }

    #region DependencyProperties

    /// <summary>表示する広告。null で自身を折り畳む。</summary>
    public static readonly DependencyProperty AdProperty = DependencyProperty.Register(
        nameof(Ad), typeof(Ad), typeof(AdView),
        new PropertyMetadata(null, OnAdChanged));

    public Ad? Ad
    {
        get => (Ad?)GetValue(AdProperty);
        set => SetValue(AdProperty, value);
    }

    /// <summary>広告取得・計測に使う SDK クライアント。</summary>
    public static readonly DependencyProperty ClientProperty = DependencyProperty.Register(
        nameof(Client), typeof(AdFlowClient), typeof(AdView),
        new PropertyMetadata(null, OnClientOrSlotChanged));

    public AdFlowClient? Client
    {
        get => (AdFlowClient?)GetValue(ClientProperty);
        set => SetValue(ClientProperty, value);
    }

    /// <summary>取得対象スロット ID。</summary>
    public static readonly DependencyProperty SlotIdProperty = DependencyProperty.Register(
        nameof(SlotId), typeof(string), typeof(AdView),
        new PropertyMetadata(null, OnClientOrSlotChanged));

    public string? SlotId
    {
        get => (string?)GetValue(SlotIdProperty);
        set => SetValue(SlotIdProperty, value);
    }

    /// <summary>解決済みの広告画像。テンプレートの Image がバインドする。</summary>
    private static readonly DependencyPropertyKey ImageSourcePropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(ImageSource), typeof(ImageSource), typeof(AdView),
        new PropertyMetadata(null));

    public static readonly DependencyProperty ImageSourceProperty = ImageSourcePropertyKey.DependencyProperty;

    public ImageSource? ImageSource
    {
        get => (ImageSource?)GetValue(ImageSourceProperty);
        private set => SetValue(ImageSourcePropertyKey, value);
    }

    /// <summary>画像キャッシュ先ディレクトリ。null なら既定（%LocalAppData%/AdFlow/images）。</summary>
    public static readonly DependencyProperty ImageCacheDirectoryProperty = DependencyProperty.Register(
        nameof(ImageCacheDirectory), typeof(string), typeof(AdView),
        new PropertyMetadata(null));

    public string? ImageCacheDirectory
    {
        get => (string?)GetValue(ImageCacheDirectoryProperty);
        set => SetValue(ImageCacheDirectoryProperty, value);
    }

    #endregion

    private static void OnAdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (AdView)d;
        // 広告が入れ替わったのでインプレッション済みフラグをリセット。
        view._impressedAdId = null;
        view.ImageSource = null;
        view.ApplyAd();
    }

    private static void OnClientOrSlotChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (AdView)d;
        // Client と SlotId が揃えば取得を試みる。
        _ = view.LoadAdAsync();
    }

    /// <summary>Client と SlotId が揃っていれば広告を取得して <see cref="Ad"/> に設定する（例外は投げない）。</summary>
    public async Task LoadAdAsync()
    {
        var client = Client;
        var slot = SlotId;
        if (client == null || string.IsNullOrEmpty(slot))
        {
            // Client/SlotId が外れたら進行中の取得を止めて広告を消す（折り畳む）。
            // 例: ライセンス済み(Pro) で Client=null に切り替わったとき、表示中の広告を確実に消す。
            _loadCts?.Cancel();
            Ad = null;
            return;
        }

        _loadCts?.Cancel();
        var cts = new CancellationTokenSource();
        _loadCts = cts;

        try
        {
            Ad? ad = await client.GetAdAsync(slot!, cts.Token).ConfigureAwait(true);
            if (!cts.IsCancellationRequested)
            {
                Ad = ad;
            }
        }
        catch
        {
            // 取得失敗は握り潰す（SDK 契約上ここへは来ない想定だが保険）。
            if (!cts.IsCancellationRequested)
            {
                Ad = null;
            }
        }
    }

    /// <summary>現在の <see cref="Ad"/> に合わせて表示を更新する。</summary>
    private void ApplyAd()
    {
        var ad = Ad;
        if (ad == null)
        {
            Visibility = Visibility.Collapsed;
            UpdateVisualState();
            return;
        }

        Visibility = Visibility.Visible;
        UpdateVisualState();
        _ = LoadImageAsync(ad);
        TryTrackImpression();
    }

    /// <summary>画像を要する種別なら画像を解決して <see cref="ImageSource"/> に設定する。</summary>
    private async Task LoadImageAsync(Ad ad)
    {
        _imageCts?.Cancel();

        if (!RequiresImage(ad.Type) || Client == null || string.IsNullOrEmpty(ad.Creative.Image))
        {
            ImageSource = null;
            UpdateVisualState();
            return;
        }

        var cts = new CancellationTokenSource();
        _imageCts = cts;

        Uri uri;
        try
        {
            uri = Client.ResolveImageUri(ad);
        }
        catch
        {
            // URL 解決に失敗したらプレースホルダ表示のまま。
            ImageSource = null;
            UpdateVisualState();
            return;
        }

        var bmp = await ImageLoader.LoadAsync(uri, ResolveCacheDir(), cts.Token).ConfigureAwait(true);
        if (cts.IsCancellationRequested || !ReferenceEquals(Ad, ad))
        {
            return;
        }

        // 失敗時 null → テンプレートのトリガでプレースホルダが表示される。
        ImageSource = bmp;
        UpdateVisualState();
    }

    private string ResolveCacheDir()
    {
        var dir = ImageCacheDirectory;
        if (!string.IsNullOrWhiteSpace(dir))
        {
            return dir!;
        }
        return System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AdFlow", "images");
    }

    private static bool RequiresImage(AdType type)
        => type is AdType.Banner or AdType.Square or AdType.Native;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        // 旧ハンドラを外す。
        if (_root != null)
        {
            _root.MouseLeftButtonUp -= OnRootClick;
        }
        if (_cta != null)
        {
            _cta.Click -= OnCtaClick;
        }

        _root = GetTemplateChild(PartRoot) as FrameworkElement;
        _image = GetTemplateChild(PartImage) as Image;
        _placeholder = GetTemplateChild(PartPlaceholder) as FrameworkElement;
        _textPanel = GetTemplateChild(PartTextPanel) as FrameworkElement;
        _cta = GetTemplateChild(PartCta) as System.Windows.Controls.Primitives.ButtonBase;

        if (_root != null)
        {
            _root.MouseLeftButtonUp += OnRootClick;
        }
        if (_cta != null)
        {
            _cta.Click += OnCtaClick;
        }

        UpdateVisualState();
    }

    /// <summary>種別と画像有無に応じて子要素の表示を切り替える。</summary>
    private void UpdateVisualState()
    {
        var ad = Ad;
        var type = ad?.Type ?? AdType.Unknown;
        bool wantsImage = ad != null && RequiresImage(type);
        bool hasImage = ImageSource != null;
        bool wantsText = ad != null && (type == AdType.Text || type == AdType.Native);

        if (_image != null)
        {
            _image.Visibility = (wantsImage && hasImage) ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_placeholder != null)
        {
            // 画像を要するのに未取得（失敗・読込中）ならプレースホルダを出す。
            _placeholder.Visibility = (wantsImage && !hasImage) ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_textPanel != null)
        {
            _textPanel.Visibility = wantsText ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            // 遅延表示された場合もインプレッションを取りこぼさない。
            TryTrackImpression();
        }
    }

    /// <summary>表示確定時にインプレッションを 1 回だけ計測する。</summary>
    private void TryTrackImpression()
    {
        var ad = Ad;
        var client = Client;
        if (ad == null || client == null || !IsVisible)
        {
            return;
        }
        if (_impressedAdId == ad.Id)
        {
            return;
        }
        _impressedAdId = ad.Id;
        // fire-and-forget（SDK 側で例外は握り潰される）。
        _ = client.TrackImpressionAsync(ad);
    }

    private void OnRootClick(object sender, MouseButtonEventArgs e)
    {
        OpenClick();
    }

    private void OnCtaClick(object sender, RoutedEventArgs e)
    {
        OpenClick();
    }

    /// <summary>クリック先を既定ブラウザで開き、クリックを計測する。</summary>
    private void OpenClick()
    {
        var ad = Ad;
        if (ad == null || string.IsNullOrEmpty(ad.ClickUrl))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(ad.ClickUrl) { UseShellExecute = true });
        }
        catch
        {
            // 既定ブラウザ起動失敗は無視する。
        }

        var client = Client;
        if (client != null)
        {
            _ = client.TrackClickAsync(ad);
        }
    }
}
