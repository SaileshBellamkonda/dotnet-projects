// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LogClient = GoldBull.Core.Logging.Log.LogClient;

namespace GoldBull.LogMgmt;

/// <summary>Proves <see cref="LazyGrpcLogClient"/> does not keep the failure of a resolution.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class LazyGrpcLogClientTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("tenant-a")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LogClient_AfterAFailedResolution_ResolvesAgain(string? serviceKey)
	{
		RecordingLogClient client = new();
		int attempts = 0;
		LogClient Resolve() => ++attempts == 1 ? throw new InvalidOperationException("not yet configured") : client;
		ServiceCollection services = new();
		if (serviceKey is null)
		{
			services.AddSingleton<LogClient>(_ => Resolve());
		}
		else
		{
			services.AddKeyedSingleton<LogClient>(serviceKey, (_, _) => Resolve());
		}

		await using ServiceProvider provider = services.BuildServiceProvider();
		LazyGrpcLogClient lazyClient = new(provider, serviceKey);
		Assert.Throws<InvalidOperationException>(() => lazyClient.LogClient.Value);

		Assert.Same(client, lazyClient.LogClient.Value);
	}
}
