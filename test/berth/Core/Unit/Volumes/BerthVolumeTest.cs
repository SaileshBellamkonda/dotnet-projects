// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Volumes;

public sealed class BerthVolumeTest : IClassFixture<VolumeFixture>, IAsyncLifetime
{
	private const string DESTINATION = "/tmp/";

	private const string TMPFS_DESTINATION = "/dev/shm";

	private readonly IContainer _testcontainer1;

	private readonly IContainer _testcontainer2;

	public BerthVolumeTest(VolumeFixture volumeFixture)
	{
		ArgumentNullException.ThrowIfNull(volumeFixture);

		ContainerBuilder berthBuilder = new ContainerBuilder(CommonImages.Alpine)
			.WithEntrypoint("/bin/sh", "-c")
			.WithCommand("touch /tmp/$(uname -n) && tail -f /dev/null")
			.WithVolumeMount(volumeFixture.Volume.Name, DESTINATION)
			.WithTmpfsMount(TMPFS_DESTINATION);

		_testcontainer1 = berthBuilder
			.WithHostname(nameof(_testcontainer1))
			.Build();

		_testcontainer2 = berthBuilder
			.WithHostname(nameof(_testcontainer2))
			.Build();
	}

	public async ValueTask InitializeAsync() => await Task.WhenAll(_testcontainer1.StartAsync(), _testcontainer2.StartAsync())
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync() => await Task.WhenAll(_testcontainer1.DisposeAsync().AsTask(), _testcontainer2.DisposeAsync().AsTask())
			.ConfigureAwait(false);

	[Fact]
	public async Task WithVolumeMount()
	{
		Assert.Equal(0, (await _testcontainer1.ExecAsync(new[] { "test", "-f", Path.Combine(DESTINATION, nameof(_testcontainer2)) }, TestContext.Current.CancellationToken)).ExitCode);
		Assert.Equal(0, (await _testcontainer2.ExecAsync(new[] { "test", "-f", Path.Combine(DESTINATION, nameof(_testcontainer1)) }, TestContext.Current.CancellationToken)).ExitCode);
	}

	[Fact]
	public async Task WithTmpfsVolumeMount()
	{
		Assert.Equal(0, (await _testcontainer1.ExecAsync(new[] { "test", "-d", TMPFS_DESTINATION }, TestContext.Current.CancellationToken)).ExitCode);
		Assert.Equal(0, (await _testcontainer2.ExecAsync(new[] { "test", "-d", TMPFS_DESTINATION }, TestContext.Current.CancellationToken)).ExitCode);
	}
}
