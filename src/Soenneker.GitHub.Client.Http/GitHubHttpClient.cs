using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Soenneker.Dtos.HttpClientOptions;
using Soenneker.Extensions.Configuration;
using Soenneker.GitHub.Client.Http.Abstract;
using Soenneker.HttpClients.LoggingHandler;
using Soenneker.Utils.HttpClientCache.Abstract;

namespace Soenneker.GitHub.Client.Http;

public sealed class GitHubHttpClient : IGitHubHttpClient
{
    private static readonly Uri _defaultAddress = new("https://api.github.com/");
    private readonly IHttpClientCache _httpClientCache;
    private readonly IConfiguration _config;
    private readonly ILogger<GitHubHttpClient> _logger;

    private static readonly string _prefix = nameof(GitHubHttpClient) + ":" + System.Security.Cryptography.RandomNumberGenerator.GetHexString(16, lowercase: true);
    private static long _nextId;
    private readonly string _clientId = string.Create(_prefix.Length + 16, Interlocked.Increment(ref _nextId), static (buffer, id) =>
    {
        _prefix.AsSpan().CopyTo(buffer);
        id.TryFormat(buffer[_prefix.Length..], out _, "x16");
    });
    private readonly string _uploadClientId;

    public GitHubHttpClient(IHttpClientCache httpClientCache, IConfiguration config, ILogger<GitHubHttpClient> logger)
    {
        _httpClientCache = httpClientCache;
        _config = config;
        _logger = logger;
        _uploadClientId = _clientId + ":Upload";
    }

    public ValueTask<HttpClient> Get(CancellationToken cancellationToken = default)
    {
        return _httpClientCache.Get(_clientId, this, static provider => provider.CreateOptions(null), cancellationToken);
    }

    public ValueTask<HttpClient> GetForUpload(CancellationToken cancellationToken = default)
    {
        return _httpClientCache.Get(_uploadClientId, this, static provider => provider.CreateOptions(TimeSpan.FromMinutes(10)), cancellationToken);
    }

    private HttpClientOptions CreateOptions(TimeSpan? timeout)
    {
        var token = _config.GetStringStrict("GH:Token");
        bool logging = _config.GetValue<bool>("GH:RequestResponseLogging");

        return new HttpClientOptions
        {
            BaseAddress = _defaultAddress,
            Timeout = timeout,
            DefaultRequestHeaders = new Dictionary<string, string>(4)
            {
                { "Accept", "application/vnd.github+json" },
                { "Authorization", "Bearer " + token },
                { "X-GitHub-Api-Version", "2022-11-28" },
                { "User-Agent", Guid.NewGuid().ToString() }
            },
            DelegatingHandlerFactories = logging ? [CreateLoggingFactory(_logger)] : null
        };
    }

    private static Func<System.Net.Http.DelegatingHandler> CreateLoggingFactory(ILogger logger) =>
        () => new HttpClientLoggingHandler(logger, new HttpClientLoggingOptions
        {
            LogLevel = LogLevel.Debug,
            LogRequestBody = true,
            LogResponseBody = true,
            LogQueryString = true,
            RedactedHeaders = ["Authorization"]
        });

    public void Dispose()
    {
        try
        {
            _httpClientCache.RemoveSync(_clientId);
        }
        finally
        {
            _httpClientCache.RemoveSync(_uploadClientId);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _httpClientCache.Remove(_clientId).ConfigureAwait(false);
        }
        finally
        {
            await _httpClientCache.Remove(_uploadClientId).ConfigureAwait(false);
        }
    }
}
