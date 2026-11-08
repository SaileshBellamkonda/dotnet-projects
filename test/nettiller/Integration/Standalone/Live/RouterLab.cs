// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The class fixture of a router class of the Core-only live tier: one real router node, deployed by containerlab through <c>ContainerLab</c> on first use and shared by the tests of the class.
/// </summary>
/// <remarks>
/// <para>
/// The fixture follows the rules of the live tier: the node publishes its SSH port to a port that Docker assigns (no fixed host port, because only Docker-assigned ports are forwarded
/// on Rancher Desktop/WSL2), the topology has no bind mount of its own (the lab library handles the work directory), and the deploy runs under the machine-wide deploy lock, so two test processes never
/// deploy at the same moment.
/// </para>
/// <para>
/// Before anything is deployed the environment is checked (<see cref="RouterLabPrecheck"/>): no Docker engine skips every test of the class with the reason; an engine on a WSL kernel without
/// <c>TESTCONTAINERS_HOST_OVERRIDE</c> fails them at once with the hint, instead of after the resource reaper's 60 s timeout. Once an engine answers, a lab that cannot be deployed or prepared, or a node
/// whose SSH port never answers, fails every test of the class (the failure is cached), because a broken helper that turned into a skip would let the tier disappear unnoticed.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public abstract class RouterLab : IAsyncLifetime
{
	/// <summary>The name of the router node in every router lab.</summary>
	internal const string NODE = "r1";

	/// <summary>The container port of the SSH server of every router image.</summary>
	internal const int SSH_PORT = 22;

	private static readonly TimeSpan _deployDeadline = TimeSpan.FromMinutes(10);

	private static readonly TimeSpan _sshTimeout = TimeSpan.FromMinutes(4);

	private static readonly TimeSpan _sshPollInterval = TimeSpan.FromSeconds(1);

	private readonly RouterLabEnvironment _environment;

	private readonly Lock _sync = new();

	private Task<RouterNode>? _node;

	/// <summary>Initializes a new instance of the <see cref="RouterLab"/> class on the real Docker engine.</summary>
	protected RouterLab()
		: this(RouterLabEnvironment.Default)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="RouterLab"/> class on the given environment (the hermetic tests of the fixture give it fakes).</summary>
	/// <param name="environment">The engine probe, the environment readers, the deploy and its serializer.</param>
	internal RouterLab(RouterLabEnvironment environment)
	{
		ArgumentNullException.ThrowIfNull(environment);

		_environment = environment;
	}

	/// <summary>Gets the platform name of the router, as reports and the <c>Lab</c> trait use it.</summary>
	internal abstract string Family { get; }

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		GC.SuppressFinalize(this);
		Task<RouterNode>? node;
		lock (_sync)
		{
			node = _node;
			_node = null;
		}

		if (node is null)
		{
			return;
		}

		try
		{
			RouterNode deployed = await node.ConfigureAwait(false);
			await deployed.Lab.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// The deploy failed or was skipped: it disposed whatever it had started, so there is nothing to tear down.
			_ = ex;
		}
	}

	/// <summary>Gets the router, deploying and preparing the lab on the first call; every later call returns the same node, or the same failure.</summary>
	/// <returns>The deployed router.</returns>
	/// <exception cref="SkipException">No Docker engine answers, or a prerequisite the topology skips on purpose (the VyOS image) is not available.</exception>
	/// <exception cref="XunitException">An engine answers, but the environment check failed or the lab could not be brought up.</exception>
	internal async Task<RouterNode> RequireAsync()
	{
		Task<RouterNode> node;
		lock (_sync)
		{
			_node ??= Task.Run(DeployAndPrepareAsync, CancellationToken.None);
			node = _node;
		}

		return await node.WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>Builds the topology of the lab: one node named <see cref="NODE"/> whose SSH port <see cref="SSH_PORT"/> is published to a port Docker assigns.</summary>
	/// <param name="cancellationToken">A token that abandons the build.</param>
	/// <returns>The topology.</returns>
	internal abstract Task<ContainerLabTopology> BuildTopologyAsync(CancellationToken cancellationToken);

	/// <summary>Prepares the deployed node before its SSH port is waited for (for example, a route or a password the image lacks).</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="cancellationToken">A token that abandons the preparation.</param>
	/// <returns>A task that completes when the node is prepared.</returns>
	internal virtual Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken) => Task.CompletedTask;

	/// <summary>Describes the node to the tests: its connection, its read-only show command, and the device-side commands of the tier.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="endpoint">The published SSH endpoint of the node.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The node.</returns>
	internal abstract Task<RouterNode> CreateNodeAsync(DeployedContainerLab lab, ContainerLabNodeEndpoint endpoint, CancellationToken cancellationToken);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever goes wrong bringing the lab up must fail every test of the class with its message and the lab must be torn down; a skip passes through unchanged.")]
	private async Task<RouterNode> DeployAndPrepareAsync()
	{
		DockerEngineStatus engine = await _environment.ProbeEngine(CancellationToken.None).ConfigureAwait(false);
		RouterLabVerdict verdict = RouterLabPrecheck.Evaluate(engine, _environment.ReadKernelRelease(), _environment.GetVariable(RouterLabPrecheck.HOST_OVERRIDE_VARIABLE));
		Assert.SkipWhen(verdict.Outcome == RouterLabOutcome.Skip, verdict.Reason ?? "No Docker engine is reachable.");
		if (verdict.Outcome == RouterLabOutcome.Fail)
		{
			throw new XunitException(verdict.Reason);
		}

		using CancellationTokenSource limit = new(_deployDeadline);
		DeployedContainerLab? lab = null;
		try
		{
			ContainerLabTopology topology = await BuildTopologyAsync(limit.Token).ConfigureAwait(false);
			lab = await _environment.Serialize(() => _environment.Deploy(topology, limit.Token), limit.Token).ConfigureAwait(false);
			await PrepareAsync(lab, limit.Token).ConfigureAwait(false);
			ContainerLabNodeEndpoint endpoint = lab.GetNodeEndpoint(NODE, SSH_PORT);
			await WaitForSshAsync(endpoint, limit.Token).ConfigureAwait(false);
			return await CreateNodeAsync(lab, endpoint, limit.Token).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not SkipException)
		{
			if (lab is not null)
			{
				await lab.DisposeAsync().ConfigureAwait(false);
			}

			// A failed assertion already says what is wrong: it passes through as it is.
			if (ex is XunitException)
			{
				throw;
			}

			string reason = ex is OperationCanceledException ? $"it did not finish within {_deployDeadline.TotalMinutes:F0} minutes" : $"{ex.GetType().Name}: {ex.Message}";
			throw new XunitException(
				$"The {Family} lab of the live tier could not be brought up on a Docker engine that answers, so every test of the class fails: {reason}. If published ports or the resource reaper cannot be reached from this machine (WSL with a Docker socket shared from Windows, for example Rancher Desktop), set {DockerEngineProbe.HOST_OVERRIDE_HINT} in the environment.",
				ex);
		}
	}

	private async Task WaitForSshAsync(ContainerLabNodeEndpoint endpoint, CancellationToken cancellationToken)
	{
		bool open = await new TcpPortOpenWaitStrategy().WaitUntilReadyAsync(endpoint, _sshTimeout, _sshPollInterval, cancellationToken).ConfigureAwait(false);
		Assert.True(open, $"The published SSH endpoint {endpoint.Host}:{endpoint.Port} of the {Family} node never accepted a TCP connection within {_sshTimeout.TotalMinutes:F0} minutes of a successful deploy; on WSL with Rancher Desktop set {DockerEngineProbe.HOST_OVERRIDE_HINT}.");
		bool banner = await new SshBannerWaitStrategy().WaitUntilReadyAsync(endpoint, _sshTimeout, _sshPollInterval, cancellationToken).ConfigureAwait(false);
		Assert.True(banner, $"The published SSH endpoint {endpoint.Host}:{endpoint.Port} of the {Family} node accepted TCP but never sent an SSH banner within {_sshTimeout.TotalMinutes:F0} minutes.");
	}
}
