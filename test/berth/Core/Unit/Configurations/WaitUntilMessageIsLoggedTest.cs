// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Testing;

	using Xunit;

	public sealed class WaitUntilMessageIsLoggedTest : IAsyncLifetime, IDisposable
	{
		private readonly CancellationTokenSource _cts = new CancellationTokenSource(TimeSpan.FromMinutes(1));

		private readonly IContainer _container;

		public WaitUntilMessageIsLoggedTest()
		{
			_container = new ContainerBuilder(CommonImages.Alpine)
				.WithEntrypoint("/bin/sh", "-c")
				.WithCommand("echo \"Started\" | tee /dev/stderr && trap : TERM INT; sleep infinity & wait")
				.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Started"))
				.Build();
		}

		public async ValueTask InitializeAsync()
		{
			await _container.StartAsync(_cts.Token)
				.ConfigureAwait(false);
		}

		public ValueTask DisposeAsync()
		{
			return _container.DisposeAsync();
		}

		public void Dispose()
		{
			_cts.Dispose();
		}

		[Fact]
		public void ContainerIsRunning()
		{
			Assert.Equal(TestcontainersStates.Running, _container.State);
		}
	}
}
