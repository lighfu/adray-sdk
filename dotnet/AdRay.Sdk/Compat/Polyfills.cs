// netstandard2.0 で C# の init アクセサ・required メンバ・record 等を使うための
// コンパイラ補助型のポリフィル。net9.0 では BCL に存在するため定義しない。
#if NETSTANDARD2_0
namespace System.Runtime.CompilerServices
{
    /// <summary>init アクセサを有効化するための内部マーカー型。</summary>
    internal static class IsExternalInit { }

    /// <summary>required メンバの言語機能を有効化するための属性。</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
    internal sealed class RequiredMemberAttribute : Attribute { }

    /// <summary>コンパイラ機能要求属性。required の実装に必要。</summary>
    [AttributeUsage(AttributeTargets.All, AllowMultiple = true, Inherited = false)]
    internal sealed class CompilerFeatureRequiredAttribute : Attribute
    {
        public CompilerFeatureRequiredAttribute(string featureName) => FeatureName = featureName;
        public string FeatureName { get; }
        public bool IsOptional { get; init; }
        public const string RefStructs = nameof(RefStructs);
        public const string RequiredMembers = nameof(RequiredMembers);
    }
}

namespace System.Diagnostics.CodeAnalysis
{
    /// <summary>コンストラクタが required メンバを全て設定することを示す属性。</summary>
    [AttributeUsage(AttributeTargets.Constructor, AllowMultiple = false, Inherited = false)]
    internal sealed class SetsRequiredMembersAttribute : Attribute { }
}
#endif
