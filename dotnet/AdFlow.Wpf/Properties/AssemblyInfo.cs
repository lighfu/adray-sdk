using System.Windows;

// テーマリソースの探索方法を宣言する。
// - ThemeDictionaryLocation.None: テーマ固有（Aero 等）の辞書は持たない。
// - ThemeDictionaryLocation.SourceAssembly: 汎用辞書 Themes/Generic.xaml を本アセンブリに持つ。
[assembly: ThemeInfo(
    ResourceDictionaryLocation.None,
    ResourceDictionaryLocation.SourceAssembly)]
