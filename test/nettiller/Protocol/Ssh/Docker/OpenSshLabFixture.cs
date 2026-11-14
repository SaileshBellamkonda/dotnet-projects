// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerLab.Testing;
using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Collection fixture of the Docker tier: one OpenSSH container for every test of the collection, started when the first test asks for it, that the tests reconfigure and put back.
/// </summary>
/// <remarks>
/// <para>
/// It composes the shared target fixture and the lab of <c>NetTiller.TestKit</c> (the container, the account, the helpers that rewrite the <c>sshd</c> configuration, rotate host
/// keys, generate client keys and read the server's log), and replaces only the connection check that fixture makes, which here goes through this package (<see cref="OpenSshProbe"/>).
/// It inherits the contract of the shared fixture: no Docker engine is a skip, a container that cannot be started or reached on an engine that answers is a failure, a bring-your-own
/// host is skipped (a test that reconfigures <c>sshd</c> needs its own container), and nothing starts before a test asks.
/// </para>
/// <para>
/// The tests of the collection run one after the other. A test that changes the server restores it in a <see langword="finally"/> block (<see cref="SshLab.RestoreAsync"/>), because the next
/// test needs the server as it was, not as a failed test left it.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a collection fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class OpenSshLabFixture : IAsyncLifetime
{
	private static readonly TimeSpan _snapshotTimeout = TimeSpan.FromSeconds(60);

	private readonly SshTargetFixture _server = new(Environment.GetEnvironmentVariable, OpenSshProbe.ProbeAsync, DockerEngineProbe.CheckAsync);

	private readonly Lock _sync = new();

	private Task<SshLab>? _lab;

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask; // Deliberately empty: nothing may start before a test that needs the container asks for it.

	/// <summary>
	/// Returns the lab for a test, or ends the test: skipped when there is no container (no Docker engine answers, or the target is a bring-your-own host), failed when the container cannot be
	/// started or reached on an engine that answers.
	/// </summary>
	/// <returns>The lab, with its original state saved.</returns>
	public async Task<SshLab> RequireAsync()
	{
		(SshTarget target, DotNet.Testcontainers.Containers.IContainer container) = await _server.RequireContainerAsync();

		Task<SshLab> lab;
		lock (_sync)
		{
			_lab ??= Task.Run(() => CreateAsync(target, container), CancellationToken.None);
			lab = _lab;
		}

		return await lab.WaitAsync(TestContext.Current.CancellationToken);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Task<SshLab>? lab;
		lock (_sync)
		{
			lab = _lab;
		}

		if (lab is not null)
		{
			try
			{
				_ = await lab.WaitAsync(_snapshotTimeout);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex; // The test that asked for the lab has already reported it; the container is disposed below either way.
			}
		}

		await _server.DisposeAsync();
	}

	/// <summary>Describes the server of a lab as the scenarios address it.</summary>
	/// <param name="lab">The lab.</param>
	/// <returns>The endpoint: the published address, the pinned key and the login of the account.</returns>
	internal static SshScenarioEndpoint EndpointOf(SshLab lab)
	{
		ArgumentNullException.ThrowIfNull(lab);

		SshTarget target = lab.Target;
		return new SshScenarioEndpoint(target.Host, target.Port, target.HostKeyFingerprintSha256, target.User, target.Password);
	}

	/// <summary>Describes the same server as the container reaches it from the inside, which is where a jump host test tunnels to.</summary>
	/// <param name="lab">The lab.</param>
	/// <returns>The endpoint: the loopback address of <c>sshd</c> inside the container, the same key and the same login.</returns>
	internal static SshScenarioEndpoint InsideEndpointOf(SshLab lab)
	{
		ArgumentNullException.ThrowIfNull(lab);

		SshTarget target = lab.Target;
		return new SshScenarioEndpoint("127.0.0.1", SshLabScripts.SSH_PORT, target.HostKeyFingerprintSha256, target.User, target.Password);
	}

	private static async Task<SshLab> CreateAsync(SshTarget target, DotNet.Testcontainers.Containers.IContainer container)
	{
		using CancellationTokenSource limit = new(_snapshotTimeout);
		SshLab lab = new(target, container);
		await lab.SnapshotAsync(limit.Token);
		return lab;
	}
}

/// <summary>
/// The xunit collection of the Docker tier: its tests share the one container of <see cref="OpenSshLabFixture"/> and run one after the other.
/// </summary>
[CollectionDefinition(NAME)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit finds a collection definition by reflection over public types.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The name says what it is: the definition of an xunit collection.")]
public sealed class OpenSshCollection : ICollectionFixture<OpenSshLabFixture>
{
	/// <summary>The name of the collection.</summary>
	public const string NAME = "OpenSsh";
}
