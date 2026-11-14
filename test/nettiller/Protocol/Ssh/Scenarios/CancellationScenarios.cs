// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Cancellation and timeouts: a cancelled wait or connect gives control back within a second, and a timeout is reported as a timeout.
/// </summary>
internal static class CancellationScenarios
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(1);

	/// <summary>A cancelled wait for output returns within a second, and the transport is still usable afterwards.</summary>
	internal static async Task CancelledWaitReturnsPromptlyAsync(CarrierServer server, CancellationToken cancellationToken)
	{
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, cancellationToken);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), cancellationToken);
		using CancellationTokenSource cancel = new();
		cancel.CancelAfter(TimeSpan.FromMilliseconds(150));

		Stopwatch watch = Stopwatch.StartNew();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.WaitForDataAsync(TimeSpan.FromMinutes(5), cancel.Token));
		watch.Stop();

		Assert.True(watch.Elapsed < _bound, $"The cancelled wait took {watch.Elapsed.TotalMilliseconds:0} ms to return.");
		Assert.True(transport.IsAlive);
		await AuthenticationScenarios.AssertShellAnswersAsync(transport, cancellationToken);
	}

	/// <summary>A token that is already cancelled stops the connect before a socket is opened.</summary>
	internal static async Task AlreadyCancelledConnectOpensNoSocketAsync(CarrierServer server)
	{
		using CancellationTokenSource cancel = new();
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			async () => await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(SshHarness.Request(server), cancel.Token));

		Assert.Equal(0, server.AcceptedConnections);
	}

	/// <summary>A connect to a server that accepts and then says nothing returns within a second of the cancellation, and the half-open connection is closed.</summary>
	internal static async Task CancelledConnectReturnsPromptlyAsync(CancellationToken cancellationToken)
	{
		using LoopbackTarget silent = new(echo: false);
		using CancellationTokenSource cancel = new();
		cancel.CancelAfter(TimeSpan.FromMilliseconds(300));
		SshOptions options = new() { HostKeyVerification = SshHostKeyVerificationMode.AcceptAny };

		Stopwatch watch = Stopwatch.StartNew();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, silent.Port, closeTimeout: TimeSpan.FromSeconds(5)), cancel.Token));
		watch.Stop();

		Assert.True(watch.Elapsed < TimeSpan.FromMilliseconds(300) + _bound, $"The cancelled connect took {watch.Elapsed.TotalMilliseconds:0} ms to return.");
		Assert.Equal(1, silent.Accepted);
		Assert.True(await StreamReading.PollAsync(() => ThreadCensus.IsSupported ? ThreadCensus.CountNamed(SshTeardown.THREAD_NAME) == 0 : true, TimeSpan.FromSeconds(10), cancellationToken), "A teardown thread was left behind by the cancelled connect.");
	}

	/// <summary>A server that never completes the handshake is reported as a timeout, within the connection timeout and a short margin.</summary>
	internal static async Task SilentServerIsAConnectTimeoutAsync(CancellationToken cancellationToken)
	{
		using LoopbackTarget silent = new(echo: false);
		SshOptions options = new() { HostKeyVerification = SshHostKeyVerificationMode.AcceptAny };
		TimeSpan timeout = TimeSpan.FromSeconds(2);

		Stopwatch watch = Stopwatch.StartNew();
		_ = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(
			async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, silent.Port, connectionTimeout: timeout, closeTimeout: TimeSpan.FromSeconds(5)), cancellationToken));
		watch.Stop();

		Assert.True(watch.Elapsed >= timeout - TimeSpan.FromMilliseconds(100), $"The timeout fired after {watch.Elapsed.TotalMilliseconds:0} ms, before the connection timeout.");
		Assert.True(watch.Elapsed < timeout + TimeSpan.FromSeconds(4), $"The timeout took {watch.Elapsed.TotalSeconds:0.0} s to be reported.");
	}

	/// <summary>A server that is not listening is a connection failure, not a hang.</summary>
	internal static async Task RefusedConnectionIsAConnectionFailureAsync(CancellationToken cancellationToken)
	{
		int closedPort;
		using (LoopbackTarget probe = new(echo: false))
		{
			closedPort = probe.Port;
		}

		SshOptions options = new() { HostKeyVerification = SshHostKeyVerificationMode.AcceptAny };

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(
			async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, closedPort), cancellationToken));

		Assert.Contains(CarrierServer.HOST, failure.Message, StringComparison.Ordinal);
	}
}
