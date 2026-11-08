// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DotNet.Testcontainers.Containers;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

// The bastion of the jump host test: an OpenSSH container of its own, so switching on TCP forwarding (which makes sshd re-execute itself) cannot disturb the tests that use the shared
// SSH target while they run in parallel. Like the shared fixture it does nothing until a jump host test asks for it. It is registered here and not in AssemblyFixtures.cs, which registers
// only the shared SSH target.
[assembly: AssemblyFixture(typeof(GoldBull.Integration.NetTiller.Standalone.JumpHostBastionFixture))]

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The SSH server of the jump host test: a second throwaway OpenSSH container (the same image, start and pinning as <see cref="SshTargetFixture"/>, in an instance of its own) whose
/// <c>sshd</c> is switched to <c>AllowTcpForwarding yes</c>, which the image disables, and reloaded once for the whole run.
/// </summary>
/// <remarks>
/// <para>
/// The container is its own bastion: the test logs in to it and asks it to open a tunnel to its own <c>sshd</c> (<see cref="INSIDE_PORT"/> on <c>127.0.0.1</c> from the inside), so one
/// container serves both hops and the two hops have different pin keys. It needs a container: a bring-your-own host is never reconfigured, so the test skips against one.
/// </para>
/// <para>
/// Ready means a connection through the bastion works, not that a fixed pause has passed: after the reload the fixture polls a pinned connection through the jump host to the inside
/// address until it answers, which proves that <c>sshd</c> is back and that forwarding is live. The poll is bounded, retries connection-level errors only, and ends at once on a host key
/// or login failure (<see cref="SshTargetFixture.PollUntilAnsweredAsync"/>): neither can heal, and repeated login failures count against the source address on OpenSSH 10.3.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects the fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class JumpHostBastionFixture : IAsyncLifetime
{
	/// <summary>The port of <c>sshd</c> inside the container, which is where the bastion tunnels to.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
	public const int INSIDE_PORT = 2222;

	private static readonly TimeSpan _setupTimeout = TimeSpan.FromSeconds(60);

	private static readonly TimeSpan _pollDelay = TimeSpan.FromMilliseconds(500);

	private readonly SshTargetFixture _server = new();

	private readonly Lock _sync = new();

	private Task? _forwarding;

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask; // Deliberately empty: nothing may start before the jump host test asks for the bastion.

	/// <summary>Gets the <c>host:port</c> key of the host-key pin of the second hop, the server as the bastion reaches it.</summary>
	public static string InsidePinKey => string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{INSIDE_PORT}");

	/// <summary>Gets the NetTiller target of the second hop, the server as the bastion reaches it.</summary>
	public static DeviceTarget InsideTarget => new("127.0.0.1", INSIDE_PORT, "linux");

	/// <summary>
	/// Returns the bastion for the jump host test, or ends the test: skipped when there is no container (no Docker engine answers, or the target is a bring-your-own host), failed when
	/// the container cannot be started on an engine that answers, is unusable, or TCP forwarding cannot be switched on.
	/// </summary>
	/// <returns>The bastion, with TCP forwarding enabled and proven by a connection through it.</returns>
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

	/// <summary>Configures the client options of a connection through the bastion to the inside address, with both host keys pinned.</summary>
	/// <param name="bastion">The bastion, as <see cref="RequireAsync"/> returned it.</param>
	/// <param name="options">The SSH options to fill.</param>
	public static void ThroughTheBastion(SshTarget bastion, SshOptions options)
	{
		ArgumentNullException.ThrowIfNull(bastion);
		ArgumentNullException.ThrowIfNull(options);

		options.JumpHost = new SshJumpHostOptions { Host = bastion.Host, Port = bastion.Port, Username = bastion.User, Password = bastion.Password };
		options.HostKeyFingerprints[InsidePinKey] = bastion.HostKeyFingerprintSha256;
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
				_ = ex; // The test that asked for the bastion has already reported it; the container is disposed below either way.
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
		// pinned connection through the bastion to the inside address, which works only once the new sshd runs with forwarding on.
		using TargetClient probe = TargetClient.Create(target, configureSsh: ssh => ThroughTheBastion(target, ssh));
		string? notReady = await SshTargetFixture.PollUntilAnsweredAsync(token => probe.Client.TestConnectionAsync(InsideTarget, token), _setupTimeout, _pollDelay);
		if (notReady is not null)
		{
			throw new InvalidOperationException($"The OpenSSH container did not accept a connection through itself after TCP forwarding was enabled: {notReady}.");
		}
	}
}
