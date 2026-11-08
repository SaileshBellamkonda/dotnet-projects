// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerLab.Testing;

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// The base of a SHARED LAB: a class fixture that deploys one containerlab lab for all the tests of a test class, lazily and only when a test asks, and tears it down when the class is done.
/// </summary>
/// <remarks>
/// <para>
/// Usage: derive one public sealed fixture per test class, describe the topology and (optionally) what must be true before the first test, and let the test class take the fixture as an
/// <see cref="IClassFixture{TFixture}"/>. Every test calls <see cref="RequireAsync"/> first:
/// </para>
/// <code>
/// public sealed class MyLab : ClabLabFixture
/// {
///     public string Password { get; } = ClabLabs.NewPassword();
///
///     protected override ContainerLabTopology BuildTopology() =&gt; ContainerLabTopologyBuilder.Create("clab-nt-my")
///         .AddOpenSshNode("n1", Password).AddAlpineNode("n2")
///         .AddLink("n1:eth1", "n2:eth1").AddLink("n1:eth2", "n2:eth2")     // one link per test
///         .Build();
///
///     protected override Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken) =&gt;
///         ClabLabs.WaitForSshAsync(lab, "n1", cancellationToken: cancellationToken);
/// }
///
/// [Collection(ContainerLabCollectionDefinition.NAME)]
/// public sealed class MyTests(MyLab labFixture) : IClassFixture&lt;MyLab&gt;
/// {
///     [Fact]
///     public async Task SomethingAsync()
///     {
///         DeployedContainerLab lab = await labFixture.RequireAsync();          // skip, fail or the shared lab
///         await ClabLabs.SetLinkAsync(lab, "n2", "eth1", up: false);           // this test owns eth1; the next one owns eth2
///         await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(ClabLabs.DeviceOptions(lab, "n1", labFixture.Password));
///         ...
///     }
/// }
/// </code>
/// <para>
/// The shared lab makes the tests of a class share state, so each test OWNS DISJOINT INTERFACES (its own link, its own addresses and files) and never depends on the order of the others. Every test class of this
/// assembly joins <see cref="ContainerLabCollectionDefinition"/>, so the labs of different classes deploy one after another; the deploy itself is also wrapped in the machine-wide deploy lock, so other test processes
/// cannot deploy at the same moment.
/// </para>
/// <para>
/// Skip or fail: when no Docker engine answers, <see cref="RequireAsync"/> skips the test with the probe's reason. When an engine answers, everything else is a FAILURE for every test of the class (the failure is
/// cached; the lab is not redeployed per test): a lab that cannot be deployed or prepared, a published port that never answers. The one other skip is a prerequisite the build of the topology skips with
/// (<c>Assert.Skip</c>, for example <see cref="ClabLabs.ResolveVyosImageAsync(CancellationToken)"/> for an image the registry denies). The deploy and the preparation run on their own bounded token (ten minutes), not the first
/// test's, so one cancelled test cannot poison the lab for the others.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public abstract class ClabLabFixture : IAsyncLifetime
{
	private static readonly TimeSpan _deployDeadline = TimeSpan.FromMinutes(10);

	private readonly Func<CancellationToken, Task<DockerEngineStatus>> _engineProbe;

	private readonly Func<ContainerLabTopology, CancellationToken, Task<DeployedContainerLab>> _deploy;

	private readonly Lock _sync = new();

	private Task<DeployedContainerLab>? _lab;

	/// <summary>Initializes a new instance of the <see cref="ClabLabFixture"/> class that asks the real Docker engine and deploys with a real helper container, under the machine-wide deploy lock.</summary>
	protected ClabLabFixture()
		: this(DockerEngineProbe.CheckAsync, DeployUnderLockAsync)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ClabLabFixture"/> class with its engine probe and deploy supplied, so the skip-or-fail rules are testable without Docker.</summary>
	/// <param name="engineProbe">Reports whether a Docker engine answers.</param>
	/// <param name="deploy">Deploys a topology.</param>
	internal ClabLabFixture(Func<CancellationToken, Task<DockerEngineStatus>> engineProbe, Func<ContainerLabTopology, CancellationToken, Task<DeployedContainerLab>> deploy)
	{
		ArgumentNullException.ThrowIfNull(engineProbe);
		ArgumentNullException.ThrowIfNull(deploy);

		_engineProbe = engineProbe;
		_deploy = deploy;
	}

	/// <inheritdoc/>
	/// <remarks>Deliberately empty: nothing is deployed before a test asks via <see cref="RequireAsync"/>, so a machine without Docker skips instead of failing here.</remarks>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	/// <summary>
	/// Gets the shared lab for the calling test, deploying it on the first call: skips the test when no Docker engine answers, fails it when the lab cannot be brought up, otherwise returns the lab that every test
	/// of the class shares.
	/// </summary>
	/// <returns>The deployed, prepared lab. It is owned by the fixture: tests must not dispose it.</returns>
	public async Task<DeployedContainerLab> RequireAsync()
	{
		Task<DeployedContainerLab> lab;
		lock (_sync)
		{
			_lab ??= Task.Run(DeployAndPrepareAsync, CancellationToken.None);
			lab = _lab;
		}

		return await lab.WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		GC.SuppressFinalize(this);
		Task<DeployedContainerLab>? lab;
		lock (_sync)
		{
			lab = _lab;
			_lab = null;
		}

		if (lab is null)
		{
			return;
		}

		try
		{
			DeployedContainerLab deployed = await lab.ConfigureAwait(false);
			await deployed.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// The deploy failed or was skipped: it disposed whatever it had started, so there is nothing to tear down.
			_ = ex;
		}
	}

	/// <summary>Describes the lab: its nodes and links. Called once, on the first <see cref="RequireAsync"/>. Override this for a topology that can be built synchronously.</summary>
	/// <returns>The topology.</returns>
	/// <exception cref="InvalidOperationException">Neither this method nor <see cref="BuildTopologyAsync"/> is overridden.</exception>
	protected virtual ContainerLabTopology BuildTopology() =>
		throw new InvalidOperationException($"{GetType().Name} must override BuildTopology or BuildTopologyAsync.");

	/// <summary>
	/// Describes the lab when that needs asynchronous work, for example resolving an image (<see cref="ClabLabs.ResolveVyosImageAsync(CancellationToken)"/> may skip the test). The default calls
	/// <see cref="BuildTopology"/>.
	/// </summary>
	/// <param name="cancellationToken">A token that abandons the work once the deploy deadline passes.</param>
	/// <returns>The topology.</returns>
	protected virtual Task<ContainerLabTopology> BuildTopologyAsync(CancellationToken cancellationToken) => Task.FromResult(BuildTopology());

	/// <summary>
	/// Runs after the deploy and before the first test gets the lab: wait for the nodes to be usable (<see cref="ClabLabs.WaitForSshAsync"/>), prepare them (<see cref="ClabLabs.PrepareFrrAsync"/>) or set up addresses.
	/// A failure fails every test of the class with its message. The default does nothing.
	/// </summary>
	/// <param name="lab">The freshly deployed lab.</param>
	/// <param name="cancellationToken">A token that abandons the work once the deploy deadline passes.</param>
	/// <returns>A task that completes when the lab is ready for tests.</returns>
	protected virtual Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken) => Task.CompletedTask;

	private static Task<DeployedContainerLab> DeployUnderLockAsync(ContainerLabTopology topology, CancellationToken cancellationToken) =>
		ContainerLabDeployLock.RunAsync(() => ContainerLabEnvironment.DeployAsync(topology, cancellationToken: cancellationToken), cancellationToken);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever goes wrong bringing the lab up must fail every test of the class with its message and the lab must be torn down; a skip passes through unchanged.")]
	private async Task<DeployedContainerLab> DeployAndPrepareAsync()
	{
		DockerEngineStatus engine = await _engineProbe(CancellationToken.None).ConfigureAwait(false);
		Assert.SkipUnless(engine.IsAvailable, engine.Reason ?? "No Docker engine is reachable.");

		using CancellationTokenSource limit = new(_deployDeadline);
		DeployedContainerLab? lab = null;
		try
		{
			ContainerLabTopology topology = await BuildTopologyAsync(limit.Token).ConfigureAwait(false);
			lab = await _deploy(topology, limit.Token).ConfigureAwait(false);
			await PrepareAsync(lab, limit.Token).ConfigureAwait(false);
			return lab;
		}
		catch (Exception ex) when (ex is not SkipException)
		{
			if (lab is not null)
			{
				await lab.DisposeAsync().ConfigureAwait(false);
			}

			// A failed assertion already says what is wrong, with diagnostics: it passes through as it is.
			if (ex is XunitException)
			{
				throw;
			}

			string reason = ex is OperationCanceledException ? $"it did not finish within {_deployDeadline.TotalMinutes:F0} minutes" : $"{ex.GetType().Name}: {ex.Message}";
			throw new XunitException(
				$"The containerlab lab of {GetType().Name} could not be brought up on a Docker engine that answers, so every test of the class fails: {reason}. If published ports or the resource reaper cannot be reached from this machine (WSL with a Docker socket shared from Windows, for example Rancher Desktop), set {DockerEngineProbe.HOST_OVERRIDE_HINT} in the environment.",
				ex);
		}
	}
}
