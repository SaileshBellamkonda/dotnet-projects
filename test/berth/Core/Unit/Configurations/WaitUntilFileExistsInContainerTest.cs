// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System;
	using System.Collections.Generic;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Testing;

	using Xunit;

	public sealed class WaitUntilFileExistsInContainerTest : IAsyncLifetime, IDisposable
	{
		private const string ContainerFilePath = "/tmp/hostname";

		private readonly CancellationTokenSource _cts = new CancellationTokenSource(TimeSpan.FromMinutes(1));

		private readonly IContainer _container = new ContainerBuilder(CommonImages.Alpine)
			.WithEntrypoint("/bin/sh", "-c")
			.WithCommand("hostname > " + ContainerFilePath + "; trap : TERM INT; sleep infinity & wait")
			.WithWaitStrategy(Wait.ForUnixContainer().UntilFileExists(ContainerFilePath, FileSystem.Container))
			.Build();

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
		public async Task ContainerIsRunning()
		{
			var execResult = await _container.ExecAsync(new List<string> { "test", "-f", ContainerFilePath }, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			Assert.Equal(0, execResult.ExitCode);
		}
	}
}
