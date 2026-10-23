// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DotNet.Testcontainers.Containers;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

// The bastion of the jump host tests: an OpenSSH container of its own, so switching on TCP forwarding (which reloads sshd) cannot disturb the tests that use the shared SSH target.
// Like the shared fixture it does nothing until a jump host test asks for it.
[assembly: AssemblyFixture(typeof(GoldBull.NetTiller.Core.BastionFixture))]

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The SSH server of the jump host tests: a second throwaway OpenSSH container (the same image, the same start and pinning as <see cref="SshTargetFixture"/>) whose <c>sshd</c> is switched to
/// <c>AllowTcpForwarding yes</c>, which the image disables, and reloaded once for the whole run.
/// </summary>
/// <remarks>
/// <para>
/// The container is its own bastion: the tests log in to it and ask it to open a tunnel to its own <c>sshd</c> (<c>127.0.0.1:2222</c> from the inside), so one container serves both
/// hops and the two hops have different pin keys. It exists only when the shared fixture resolves a container: a bring-your-own host is never reconfigured, so the jump host tests
/// skip against one. Everything the shared fixture does on failure applies here too (it never throws, the reason names <c>TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1</c>).
/// </para>
/// <para>
/// Ready means a connection through the bastion works, not that a fixed pause has passed: after the reload the fixture polls a pinned connection through the jump host to the inside address
/// until it answers, which proves that <c>sshd</c> is back and that forwarding is live. The poll is bounded, retries connection-level errors only, and ends at once on a host key or login
/// failure (<see cref="SshTargetFixture.PollUntilAnsweredAsync"/>): neither can heal, and repeated login failures count against the source address on OpenSSH 10.3.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects the fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class BastionFixture : IAsyncLifetime
{
	private static readonly TimeSpan _setupTimeout = TimeSpan.FromSeconds(60);

	private static readonly TimeSpan _pollDelay = TimeSpan.FromMilliseconds(500);

	private readonly SshTargetFixture _server = new();

	private readonly Lock _sync = new();

	private Task? _forwarding;

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask; // Deliberately empty: nothing may start before a jump host test asks for the bastion.

	/// <summary>
	/// Returns the bastion for a jump host test, or ends the test: skipped when there is no container (no Docker engine answers, or the target is a bring-your-own host), failed when a host
	/// that was asked for is unusable, the container cannot be started on an engine that answers, or TCP forwarding cannot be switched on.
	/// </summary>
	/// <returns>The bastion, with TCP forwarding enabled.</returns>
	public async Task<SshTarget> RequireAsync()
	{
		(SshTarget target, IContainer container) = await _server.RequireContainerAsync();

		Task ready;
		lock (_sync)
		{
			_forwarding ??= Task.Run(() => EnableTcpForwardingAsync(target, container), CancellationToken.None);
			ready = _forwarding;
		}

		await ready.WaitAsync(TestContext.Current.CancellationToken);
		return target;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Task? forwarding;
		lock (_sync)
		{
			forwarding = _forwarding;
		}

		if (forwarding is not null)
		{
			try
			{
				await forwarding.WaitAsync(_setupTimeout);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex; // The tests that asked for the bastion have already reported it; the container is disposed below either way.
			}
		}

		await _server.DisposeAsync();
	}

	private static async Task EnableTcpForwardingAsync(SshTarget target, IContainer container)
	{
		using CancellationTokenSource limit = new(_setupTimeout);

		ExecResult reload = await container.ExecAsync(
			["sh", "-c", "sed -i 's/^AllowTcpForwarding no/AllowTcpForwarding yes/' /config/sshd/sshd_config && grep -q '^AllowTcpForwarding yes' /config/sshd/sshd_config && kill -HUP \"$(cat /config/sshd.pid)\""],
			limit.Token);
		if (reload.ExitCode != 0)
		{
			throw new InvalidOperationException($"Enabling TCP forwarding in the OpenSSH container failed (exit code {reload.ExitCode}): {reload.Stderr}");
		}

		// sshd re-executes itself on SIGHUP and refuses connections for a moment, and a connection right after the signal can still reach the old process. Poll the real thing: a
		// pinned connection through the bastion to the container's own sshd, which works only once the new sshd runs with forwarding on.
		using ServiceProvider provider = IntegrationEnvironment.CreateProvider(target, configureSsh: ssh => IntegrationEnvironment.UseJumpHost(ssh, target));
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		string? notReady = await SshTargetFixture.PollUntilAnsweredAsync(token => client.TestConnectionAsync(IntegrationEnvironment.JumpTarget, token), _setupTimeout, _pollDelay);
		if (notReady is not null)
		{
			throw new InvalidOperationException($"The OpenSSH container did not accept a connection through itself after TCP forwarding was enabled: {notReady}.");
		}
	}
}
