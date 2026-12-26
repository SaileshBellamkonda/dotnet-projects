// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System.Diagnostics.CodeAnalysis;
	using System.IO;
	using System.Threading.Tasks;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Testing;
	using GoldBull.Berth.Tests.Fixtures;

	using Xunit;

	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "xUnit and the code under test pass the arguments.")]
	public sealed class TestcontainersVolumeTest : IClassFixture<VolumeFixture>, IAsyncLifetime
	{
		private const string Destination = "/tmp/";

		private const string TmpfsDestination = "/dev/shm";

		private readonly IContainer _testcontainer1;

		private readonly IContainer _testcontainer2;

		public TestcontainersVolumeTest(VolumeFixture volumeFixture)
		{
			var testcontainersBuilder = new ContainerBuilder(CommonImages.Alpine)
				.WithEntrypoint("/bin/sh", "-c")
				.WithCommand("touch /tmp/$(uname -n) && tail -f /dev/null")
				.WithVolumeMount(volumeFixture.Volume.Name, Destination)
				.WithTmpfsMount(TmpfsDestination);

			_testcontainer1 = testcontainersBuilder
				.WithHostname(nameof(_testcontainer1))
				.Build();

			_testcontainer2 = testcontainersBuilder
				.WithHostname(nameof(_testcontainer2))
				.Build();
		}

		public async ValueTask InitializeAsync()
		{
			await Task.WhenAll(_testcontainer1.StartAsync(), _testcontainer2.StartAsync())
				.ConfigureAwait(false);
		}

		public async ValueTask DisposeAsync()
		{
			await Task.WhenAll(_testcontainer1.DisposeAsync().AsTask(), _testcontainer2.DisposeAsync().AsTask())
				.ConfigureAwait(false);
		}

		[Fact]
		public async Task WithVolumeMount()
		{
			Assert.Equal(0, (await _testcontainer1.ExecAsync(new[] { "test", "-f", Path.Combine(Destination, nameof(_testcontainer2)) }, TestContext.Current.CancellationToken)).ExitCode);
			Assert.Equal(0, (await _testcontainer2.ExecAsync(new[] { "test", "-f", Path.Combine(Destination, nameof(_testcontainer1)) }, TestContext.Current.CancellationToken)).ExitCode);
		}

		[Fact]
		public async Task WithTmpfsVolumeMount()
		{
			Assert.Equal(0, (await _testcontainer1.ExecAsync(new[] { "test", "-d", TmpfsDestination }, TestContext.Current.CancellationToken)).ExitCode);
			Assert.Equal(0, (await _testcontainer2.ExecAsync(new[] { "test", "-d", TmpfsDestination }, TestContext.Current.CancellationToken)).ExitCode);
		}
	}
}
