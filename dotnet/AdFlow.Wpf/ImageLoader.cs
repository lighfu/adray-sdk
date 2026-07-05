using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace AdFlow.Wpf;

/// <summary>
/// URL から画像を非同期に取得し <see cref="BitmapImage"/> へ変換するローダ。
/// 取得したバイト列は URL のハッシュ名でローカルにキャッシュする。
/// 失敗しても例外を投げず null を返す（fire-and-forget な描画のため）。
/// </summary>
public static class ImageLoader
{
    // プロセス内共有の HttpClient（ソケット枯渇回避）。
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(15),
    };

    /// <summary>
    /// 画像を読み込む。まずローカルキャッシュを参照し、無ければ取得してキャッシュへ保存する。
    /// </summary>
    /// <param name="uri">画像の絶対 URL。file スキームも可。</param>
    /// <param name="cacheDir">キャッシュ保存先ディレクトリ。null/空ならキャッシュしない。</param>
    /// <param name="ct">キャンセルトークン。</param>
    /// <returns>凍結済み <see cref="BitmapImage"/>。失敗時は null。</returns>
    public static async Task<BitmapImage?> LoadAsync(Uri uri, string? cacheDir, CancellationToken ct = default)
    {
        if (uri == null)
        {
            return null;
        }

        try
        {
            string? cachePath = ResolveCachePath(uri, cacheDir);

            // 1) キャッシュ命中ならそこから読む。
            if (cachePath != null && File.Exists(cachePath))
            {
                var cached = TryDecode(await ReadAllBytesAsync(cachePath, ct).ConfigureAwait(false));
                if (cached != null)
                {
                    return cached;
                }
                // 破損キャッシュは無視して再取得へ。
            }

            // 2) バイト列を取得する。
            byte[] bytes = await FetchBytesAsync(uri, ct).ConfigureAwait(false);

            // 3) キャッシュへ保存（失敗は握り潰す）。
            if (cachePath != null)
            {
                TryWriteCache(cachePath, bytes);
            }

            return TryDecode(bytes);
        }
        catch
        {
            // ネットワーク・I/O・デコード等いかなる失敗も null に落とす。
            return null;
        }
    }

    private static async Task<byte[]> FetchBytesAsync(Uri uri, CancellationToken ct)
    {
        if (uri.IsFile)
        {
            return await ReadAllBytesAsync(uri.LocalPath, ct).ConfigureAwait(false);
        }
        return await Http.GetByteArrayAsync(uri).ConfigureAwait(false);
    }

    /// <summary>バイト列を OnLoad+Freeze で <see cref="BitmapImage"/> にデコードする。</summary>
    private static BitmapImage? TryDecode(byte[]? bytes)
    {
        if (bytes == null || bytes.Length == 0)
        {
            return null;
        }
        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            // ストリームを即時読み込みしハンドルを残さない。
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.None;
            bmp.StreamSource = ms;
            bmp.EndInit();
            // 別スレッド／再利用のため凍結する。
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>URL のハッシュから拡張子付きのキャッシュファイルパスを組み立てる。</summary>
    private static string? ResolveCachePath(Uri uri, string? cacheDir)
    {
        if (string.IsNullOrWhiteSpace(cacheDir))
        {
            return null;
        }

        string hash = Sha256Hex(uri.AbsoluteUri);
        string ext = SafeExtension(uri);
        return Path.Combine(cacheDir, hash + ext);
    }

    private static string SafeExtension(Uri uri)
    {
        try
        {
            string ext = Path.GetExtension(uri.AbsolutePath);
            // 妥当な拡張子（記号なし・短い）だけ採用する。
            if (!string.IsNullOrEmpty(ext) && ext.Length <= 6)
            {
                foreach (char c in ext)
                {
                    if (c != '.' && !char.IsLetterOrDigit(c))
                    {
                        return ".img";
                    }
                }
                return ext;
            }
        }
        catch
        {
            // ignore
        }
        return ".img";
    }

    private static string Sha256Hex(string input)
    {
        using var sha = SHA256.Create();
        byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
        var sb = new StringBuilder(hash.Length * 2);
        foreach (byte b in hash)
        {
            sb.Append(b.ToString("x2"));
        }
        return sb.ToString();
    }

    private static void TryWriteCache(string cachePath, byte[] bytes)
    {
        try
        {
            string? dir = Path.GetDirectoryName(cachePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllBytes(cachePath, bytes);
        }
        catch
        {
            // キャッシュ保存失敗は致命ではない。
        }
    }

    private static async Task<byte[]> ReadAllBytesAsync(string path, CancellationToken ct)
    {
#if NET
        return await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
#else
        ct.ThrowIfCancellationRequested();
        return File.ReadAllBytes(path);
#endif
    }
}
