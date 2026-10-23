// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Docker-tier integration tests of the open lease against a real OpenSSH server: one connection that serves the shell session and an exec channel of the SSH facility, the slot that the lease holds, and the end of the lease.
/// </summary>
/// <remarks>
/// The server comes from the shared <see cref="SshTargetFixture"/> (see <see cref="IntegrationEnvironment"/>); the tests only read from the server. They use the system clock and real sockets, and are tagged
/// <c>Category=Docker</c> so that <c>--filter-not-trait "Category=Docker"</c> leaves them out.
/// </remarks>
/// <param name="fixture">The shared SSH server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpenLeaseSshIntegrationTests(SshTargetFixture fixture) : IDisposable
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private static readonly TimeSpan _readLimit = TimeSpan.FromSeconds(30);

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private INetTillerDeviceClient CreateClient(SshTarget target, Action<NetTillerOptions>? configure = null)
	{
		ServiceProvider provider = IntegrationEnvironment.CreateProvider(target, configure);
		_providers.Add(provider);
		return provider.GetRequiredService<INetTillerDeviceClient>();
	}

	private static async Task<string> ReadToEndAsync(Stream stream, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_readLimit);
		using StreamReader reader = new(stream, leaveOpen: true);
		return await reader.ReadToEndAsync(limit.Token);
	}

	/// <summary>
	/// Verifies that one lease serves the shell session and an exec channel of the SSH facility over the same connection, and that the facility is the same instance on the second ask.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task OpenAsync_ServesTheShellAndAnExecChannelOnOneConnection()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		INetTillerDeviceClient client = CreateClient(target);
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Act
		await using DeviceSessionLease lease = await client.OpenAsync(target.ToDeviceTarget(), cancellationToken: ct);
		CommandResult shell = await lease.Session.SendCommandAsync("echo shell-$((40+2))", cancellationToken: ct);
		ISshChannelProvider? ssh = await lease.GetCapabilityAsync<ISshChannelProvider>(ct);
		ISshChannelProvider? again = await lease.GetCapabilityAsync<ISshChannelProvider>(ct);

		// Assert
		Assert.Equal("shell-42", shell.Output.Trim());
		Assert.NotNull(ssh);
		Assert.Same(ssh, again);
		await using ISshChannel channel = await ssh.OpenExecAsync("echo exec-$((40+2))", cancellationToken: ct);
		string output = await ReadToEndAsync(channel.Stream, ct);
		SshChannelExit exit = await channel.WaitForExitAsync(ct);
		Assert.Equal("exec-42", output.Trim());
		Assert.Equal(0, exit.ExitStatus);
		Assert.NotEqual(0, lease.FenceToken);
		Assert.False(lease.LostToken.IsCancellationRequested);
	}

	/// <summary>
	/// Verifies that the lease holds the slot of the device against a real server: with a limit of one session the next open waits and is refused, and it succeeds once the lease is disposed.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task OpenAsync_HoldsTheSlotUntilTheLeaseIsDisposed()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		INetTillerDeviceClient client = CreateClient(target, o =>
		{
			o.MaxConcurrentSessionsPerDevice = 1;
			o.SessionAcquireTimeout = TimeSpan.FromMilliseconds(300);
		});
		CancellationToken ct = TestContext.Current.CancellationToken;
		DeviceSessionLease first = await client.OpenAsync(target.ToDeviceTarget(), cancellationToken: ct);

		// Act
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => client.OpenAsync(target.ToDeviceTarget(), cancellationToken: ct));
		await first.DisposeAsync();
		await using DeviceSessionLease second = await client.OpenAsync(target.ToDeviceTarget(), cancellationToken: ct);

		// Assert
		CommandResult result = await second.Session.SendCommandAsync("echo second", cancellationToken: ct);
		Assert.Equal("second", result.Output.Trim());
		Assert.Throws<ObjectDisposedException>(() => first.Session);
	}

	/// <summary>
	/// Verifies that the end of a lease closes the connection: an exec channel that was opened on it is no longer usable afterwards, and the disposal does not throw.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DisposeAsync_ClosesTheConnectionOfTheFacility()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		INetTillerDeviceClient client = CreateClient(target);
		CancellationToken ct = TestContext.Current.CancellationToken;
		DeviceSessionLease lease = await client.OpenAsync(target.ToDeviceTarget(), cancellationToken: ct);
		ISshChannelProvider ssh = Assert.IsAssignableFrom<ISshChannelProvider>(await lease.GetCapabilityAsync<ISshChannelProvider>(ct));
		DeviceSession session = lease.Session;

		// Act
		await lease.DisposeAsync();

		// Assert
		Assert.False(session.IsAlive);
		_ = await Assert.ThrowsAnyAsync<Exception>(async () => await ssh.OpenExecAsync("echo late", cancellationToken: ct));
	}
}
