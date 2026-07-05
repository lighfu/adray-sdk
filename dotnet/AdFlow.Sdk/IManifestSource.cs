using System.Threading;
using System.Threading.Tasks;

namespace AdFlow.Sdk;

/// <summary>manifest 取得の抽象。テストでスタブに差し替え可能。</summary>
public interface IManifestSource
{
    /// <summary>manifest を取得する。実装は例外を投げない（失敗時は last-good→Empty）。</summary>
    Task<Manifest> GetAsync(CancellationToken ct);
}
