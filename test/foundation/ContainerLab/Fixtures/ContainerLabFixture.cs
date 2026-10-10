// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Fixtures;

/// <summary>
/// Finds, once per test run and only when a test asks for it, whether this library's own Docker-backed tests can
/// run: a Docker engine answers a ping, and a minimal containerlab helper container can actually be started and
/// validate a trivial topology.
/// </summary>
/// <remarks>
/// <para>
/// The tier needs no switch: it is detected. <c>DockerEngineProbe</c> (in <c>ContainerLab.Testing</c>, shared with the NetTiller test projects) pings the
/// Docker engine once per process, and when none answers the tests skip with that reason, which is the only skip there is.
/// </para>
/// <para>
/// The fixture never throws, and <see cref="InitializeAsync"/> is deliberately empty: nothing starts before a test
/// asks for it via <see cref="RequireAsync"/>. When an engine answers, a probe that cannot validate a trivial topology — the
/// <c>ghcr.io/srl-labs/clab</c> image cannot be pulled, the helper container cannot be started and verified usable, the
/// helper's bind mounts keep failing past its own retries — resolves to a failure, not a skip: the tier was
/// available, and hiding a broken helper as a skip would let the whole tier disappear unnoticed. <see cref="RequireAsync"/>
/// ends the test accordingly. A test's own deploy failing (including a <see cref="ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE"/>-coded
/// exception) is a failure too: tests deploy through <see cref="DeployAsync"/>, which is <see cref="ContainerLabEnvironment.DeployAsync"/> under the machine-wide deploy lock.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects the fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class ContainerLabFixture : IAsyncLifetime
{
	private readonly Func<CancellationToken, Task<DockerEngineStatus>> _engineProbe;
	private readonly Func<CancellationToken, Task> _validate;
	private readonly Lock _sync = new();
	private Task<ContainerLabDockerResolution>? _resolution;

	/// <summary>Initializes a new instance of the <see cref="ContainerLabFixture"/> class that asks the real Docker engine and validates with a real helper container.</summary>
	public ContainerLabFixture()
		: this(DockerEngineProbe.CheckAsync, ValidateProbeTopologyAsync)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ContainerLabFixture"/> class with its Docker engine probe and its validation supplied, so the resolution rules are testable without Docker.</summary>
	/// <param name="engineProbe">Reports whether a Docker engine answers.</param>
	/// <param name="validate">Validates a trivial topology through a helper container; it throws when the helper container or Docker is not usable.</param>
	internal ContainerLabFixture(Func<CancellationToken, Task<DockerEngineStatus>> engineProbe, Func<CancellationToken, Task> validate)
	{
		ArgumentNullException.ThrowIfNull(engineProbe);
		ArgumentNullException.ThrowIfNull(validate);

		_engineProbe = engineProbe;
		_validate = validate;
	}

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	/// <summary>
	/// Probes whether the containerlab Docker tier can run, looking only on the first call. Later calls, from any test, share the result.
	/// </summary>
	/// <param name="cancellationToken">A token that abandons waiting for the result; the probe itself continues, bounded by the helper container's own startup timeout and retry budget.</param>
	/// <returns>The resolution: available, why it cannot be provided (a skip), or why it is broken (a failure).</returns>
	public Task<ContainerLabDockerResolution> ResolveAsync(CancellationToken cancellationToken = default)
	{
		Task<ContainerLabDockerResolution> resolution;
		lock (_sync)
		{
			_resolution ??= Task.Run(() => ProbeAsync(CancellationToken.None), CancellationToken.None);
			resolution = _resolution;
		}

		return resolution.WaitAsync(cancellationToken);
	}

	/// <summary>
	/// Ends the calling test when the containerlab Docker tier is not usable: skipped when no Docker engine answers, failed when an engine answers but the helper container cannot validate a trivial topology.
	/// </summary>
	/// <returns>A <see cref="Task"/> that completes when the tier is confirmed available; the test is skipped or failed (never returns) otherwise.</returns>
	public async Task RequireAsync()
	{
		ContainerLabDockerResolution resolution = await ResolveAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		if (resolution.IsFailure)
		{
			Assert.Fail(resolution.Reason ?? "The containerlab Docker tier is not usable.");
		}

		Assert.SkipUnless(resolution.IsAvailable, resolution.Reason ?? "The containerlab Docker tier is not available.");
	}

	/// <summary>
	/// Deploys a topology exactly like <see cref="ContainerLabEnvironment.DeployAsync"/>, but while holding the machine-wide deploy lock (<c>ContainerLabDeployLock</c>, in <c>ContainerLab.Testing</c>), so this test
	/// process never deploys a lab at the same moment as <c>NetTiller.Integration.Workflow.Tests</c> running in another process on the same Docker daemon (simultaneous deploys compete
	/// for the daemon's CPU and memory). Only the deploy is locked, never the test body.
	/// </summary>
	/// <param name="topology">The topology to deploy.</param>
	/// <param name="cancellationToken">A token that abandons waiting for the lock and the deploy.</param>
	/// <returns>The deployed lab; the caller disposes it.</returns>
	public static Task<DeployedContainerLab> DeployAsync(ContainerLabTopology topology, CancellationToken cancellationToken = default) =>
		ContainerLabDeployLock.RunAsync(() => ContainerLabEnvironment.DeployAsync(topology, cancellationToken: cancellationToken), cancellationToken);

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The fixture must never throw: whatever goes wrong while probing the tier becomes the reason it is reported unavailable (no engine) or failed (an engine that answers but a helper that is unusable), so the actual test methods end accordingly.")]
	private async Task<ContainerLabDockerResolution> ProbeAsync(CancellationToken cancellationToken)
	{
		try
		{
			DockerEngineStatus engine = await _engineProbe(cancellationToken).ConfigureAwait(false);
			if (!engine.IsAvailable)
			{
				return ContainerLabDockerResolution.Unavailable(engine.Reason ?? "No Docker engine is reachable.");
			}

			await _validate(cancellationToken).ConfigureAwait(false);
			return ContainerLabDockerResolution.Available();
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			return ContainerLabDockerResolution.Failed($"The Docker engine answers, but the containerlab helper container is not usable: {Describe(ex)}. If published ports or the resource reaper cannot be reached from this machine (WSL with a Docker socket shared from Windows, for example Rancher Desktop), set {DockerEngineProbe.HOST_OVERRIDE_HINT} in the environment.");
		}
	}

	private static async Task ValidateProbeTopologyAsync(CancellationToken cancellationToken)
	{
		ContainerLabTopology probeTopology = ContainerLabTopologyBuilder.Create("clab-probe")
			.AddNode("n1", kind: "linux", image: "alpine:latest")
			.Build();
		await ContainerLabEnvironment.ValidateAsync(probeTopology, cancellationToken: cancellationToken).ConfigureAwait(false);
	}

	private static string Describe(Exception exception) => $"{exception.GetType().Name}: {exception.Message.Split('\n')[0].Trim()}";
}

/// <summary>The result of <see cref="ContainerLabFixture.ResolveAsync"/>: whether the containerlab Docker tier can run, and why not when it cannot.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Returned from ContainerLabFixture.ResolveAsync, a public method on the public fixture type xunit injects into test class constructors.")]
public sealed record ContainerLabDockerResolution
{
	/// <summary>Gets whether the tier is available.</summary>
	public required bool IsAvailable { get; init; }

	/// <summary>Gets whether the tier is broken and not merely unavailable: a Docker engine answers, but the helper container cannot be used.</summary>
	/// <value><see langword="true"/> when the calling test must fail; <see langword="false"/> otherwise (available, or unavailable and skipped).</value>
	public bool IsFailure { get; init; }

	/// <summary>Gets why the tier is not available.</summary>
	/// <value>A human-readable reason, or <see langword="null"/> when <see cref="IsAvailable"/> is <see langword="true"/>.</value>
	public string? Reason { get; init; }

	/// <summary>Creates an available resolution.</summary>
	/// <returns>A resolution with <see cref="IsAvailable"/> set to <see langword="true"/>.</returns>
	public static ContainerLabDockerResolution Available() => new() { IsAvailable = true };

	/// <summary>Creates an unavailable resolution, to be reported as a skip: no Docker engine answers.</summary>
	/// <param name="reason">Why the tier is not available.</param>
	/// <returns>A resolution with <see cref="IsAvailable"/> set to <see langword="false"/>.</returns>
	public static ContainerLabDockerResolution Unavailable(string reason) => new() { IsAvailable = false, Reason = reason };

	/// <summary>Creates a failed resolution, to be reported as a failure: a Docker engine answers, but the helper container cannot be used.</summary>
	/// <param name="reason">Why the tier is broken.</param>
	/// <returns>A resolution with <see cref="IsAvailable"/> set to <see langword="false"/> and <see cref="IsFailure"/> set to <see langword="true"/>.</returns>
	public static ContainerLabDockerResolution Failed(string reason) => new() { IsAvailable = false, IsFailure = true, Reason = reason };
}
