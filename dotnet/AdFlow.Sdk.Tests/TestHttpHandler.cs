using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace AdFlow.Sdk.Tests;

/// <summary>テスト用の HttpMessageHandler スタブ。応答を差し替え、リクエストを記録する。</summary>
public sealed class TestHttpHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

    public List<HttpRequestMessage> Requests { get; } = new();
    public int CallCount => Requests.Count;

    public TestHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        _responder = responder;
    }

    /// <summary>常に指定ステータス＋本文を返すハンドラ。</summary>
    public static TestHttpHandler WithResponse(HttpStatusCode status, string body)
        => new(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent(body),
        });

    /// <summary>常に例外を投げるハンドラ（ネットワーク障害を模す）。</summary>
    public static TestHttpHandler Throwing()
        => new(_ => throw new HttpRequestException("simulated network failure"));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(_responder(request));
    }
}
