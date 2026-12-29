// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Tests.Unit;

public sealed class WaitUntilExternalTcpPortIsAvailable : IAsyncLifetime
{
	private const ushort LISTENING_PORT = 49152;

	private const ushort MAPPED_PORT = 49153;

	private const ushort UNMAPPED_PORT = 49154;

	private readonly IContainer _container = new ContainerBuilder(CommonImages.Socat)
		.WithCommand("-v")
		.WithCommand($"TCP-LISTEN:{LISTENING_PORT},crlf,reuseaddr,fork")
		.WithCommand("EXEC:cat")
		.WithPortBinding(LISTENING_PORT, true)
		.WithPortBinding(MAPPED_PORT, true)
		.WithWaitStrategy(Wait.ForUnixContainer().UntilExternalTcpPortIsAvailable(LISTENING_PORT))
		.Build();

	public async ValueTask InitializeAsync()
	{
		await _container.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _container.DisposeAsync();
	}

	[Fact]
	public async Task SucceedsWhenPortIsMappedAndListening()
	{
		// Given
		var waitStrategy = new UntilExternalTcpPortIsAvailable(LISTENING_PORT);

		// When
		var success = await waitStrategy.UntilAsync(_container)
			.ConfigureAwait(true);

		// Then
		Assert.True(success);
	}

	[Fact]
	public async Task SucceedsWhenPortIsMappedButNotListening()
	{
		RuntimeSkips.IfNoUserlandProxy();

		// Given
		var waitStrategy = new UntilExternalTcpPortIsAvailable(MAPPED_PORT);

		// When
		var success = await waitStrategy.UntilAsync(_container)
			.ConfigureAwait(true);

		// Then
		Assert.True(success);
	}

	[Fact]
	public Task ThrowsWhenPortIsNotMapped()
	{
		var waitStrategy = new UntilExternalTcpPortIsAvailable(UNMAPPED_PORT);
		return Assert.ThrowsAsync<InvalidOperationException>(() => waitStrategy.UntilAsync(_container));
	}
}
