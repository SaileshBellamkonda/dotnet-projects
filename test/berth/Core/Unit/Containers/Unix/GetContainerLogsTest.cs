// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Containers.Unix;

public sealed class GetContainerLogsTest : IAsyncLifetime
{
	private readonly IContainer _container = new ContainerBuilder(CommonImages.Nginx)
		.WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(80))
		.Build();

	[Fact]
	public async Task GetLogsShouldNotBeEmpty()
	{
		(string? stdout, string _) = await _container.GetLogsAsync(ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.NotEmpty(stdout);
	}

	[Fact]
	public async Task GetLogsShouldBeEmptyWhenSinceIsOutOfDateRage()
	{
		(string? stdout, string? stderr) = await _container.GetLogsAsync(since: DateTime.Now.AddDays(1), ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Empty(stdout);
		Assert.Empty(stderr);
	}

	[Fact]
	public async Task GetLogsShouldBeEmptyWhenUntilIsOutOfDateRage()
	{
		(string? stdout, string? stderr) = await _container.GetLogsAsync(until: DateTime.Now.AddDays(-1), ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Empty(stdout);
		Assert.Empty(stderr);
	}

	public async ValueTask InitializeAsync() => await _container.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _container.DisposeAsync();
}
