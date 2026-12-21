using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Soenneker.Utils.HttpClientCache;

namespace Soenneker.GitHub.Client.Http.Tests;

public sealed class ClientIsolationTests
{
    [Test]
    public async Task Clients_are_reused_only_within_the_same_provider(CancellationToken cancellationToken)
    {
        using var cache = new HttpClientCache();
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["GH:Token"] = "example";

        await using var first = new GitHubHttpClient(cache, config, NullLogger<GitHubHttpClient>.Instance);
        await using var second = new GitHubHttpClient(cache, config, NullLogger<GitHubHttpClient>.Instance);
        var client = await first.Get(cancellationToken: cancellationToken);
        if (client != await first.Get(cancellationToken: cancellationToken) || client == await second.Get(cancellationToken: cancellationToken))
            throw new InvalidOperationException("Unexpected cache sharing.");

        var other = await first.GetForUpload(cancellationToken);
        if (other == client || other != await first.GetForUpload(cancellationToken))
            throw new InvalidOperationException("Unexpected secondary client.");
    }
}
