// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Networks;

public sealed class BerthNetworkTest : IClassFixture<NetworkFixture>, IAsyncLifetime
{
	private const string ALIAS_SUFFIX = "-alias";

	private readonly IContainer _container1;

	private readonly IContainer _container2;

	public BerthNetworkTest(NetworkFixture networkFixture)
	{
		ArgumentNullException.ThrowIfNull(networkFixture);

		RuntimeSkips.IfNoNetworkAliases();

		ContainerBuilder containerBuilder = new ContainerBuilder(CommonImages.Alpine)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.WithNetwork(networkFixture.Network.Name);

		_container1 = containerBuilder
			.WithNetworkAliases(nameof(_container1) + ALIAS_SUFFIX)
			.Build();

		_container2 = containerBuilder
			.WithNetworkAliases(nameof(_container2) + ALIAS_SUFFIX)
			.Build();
	}

	public async ValueTask InitializeAsync() => await Task.WhenAll(_container1.StartAsync(), _container2.StartAsync())
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync() => await Task.WhenAll(_container1.DisposeAsync().AsTask(), _container2.DisposeAsync().AsTask())
			.ConfigureAwait(false);

	[Fact]
	public async Task PingContainer()
	{
		// Given
		const string destination = nameof(_container2) + ALIAS_SUFFIX;

		// When
		ExecResult execResult = await _container1.ExecAsync(new[] { "ping", "-c", "1", destination }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(0, execResult.ExitCode);
	}
}
