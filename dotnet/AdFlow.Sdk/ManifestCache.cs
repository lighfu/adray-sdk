using System;
using System.IO;
using System.Text.Json;

namespace AdFlow.Sdk;

/// <summary>
/// last-good manifest のローカルファイルキャッシュ。read/write は例外を投げず、
/// 破損・欠損時は null を返す。
/// </summary>
public sealed class ManifestCache
{
    private readonly string _directory;
    private readonly string _filePath;

    public ManifestCache(string directory)
    {
        _directory = directory;
        _filePath = Path.Combine(directory, "manifest.json");
    }

    /// <summary>キャッシュファイルのパス。</summary>
    public string FilePath => _filePath;

    /// <summary>最終書込時刻（UTC）。ファイルが無ければ null。TTL 判定に使用。</summary>
    public DateTime? LastWriteTimeUtc
    {
        get
        {
            try
            {
                return File.Exists(_filePath) ? File.GetLastWriteTimeUtc(_filePath) : (DateTime?)null;
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>キャッシュを読み、Manifest を返す。欠損・破損時は null（例外を投げない）。</summary>
    public Manifest? ReadLastGood()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return null;
            }

            var json = File.ReadAllText(_filePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            // 破損検出のため一度パースを試みる
            using (JsonDocument.Parse(json)) { }

            return Manifest.Parse(json);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>生の manifest JSON を書き込む。失敗しても例外を投げない。</summary>
    public void Write(string json)
    {
        try
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(_filePath, json);
        }
        catch
        {
            // 書込失敗は握り潰す（計測・取得を止めない）
        }
    }
}
