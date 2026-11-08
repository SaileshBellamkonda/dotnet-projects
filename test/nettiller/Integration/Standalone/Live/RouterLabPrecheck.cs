// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerLab.Testing;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>What the environment check of a router lab decided.</summary>
internal enum RouterLabOutcome
{
	/// <summary>The lab is deployed.</summary>
	Run,

	/// <summary>Every test of the class is skipped with the reason: the environment cannot provide the tier.</summary>
	Skip,

	/// <summary>Every test of the class fails with the reason: the environment can provide the tier, but is set up so that the deploy would fail.</summary>
	Fail,
}

/// <summary>The decision of the environment check of a router lab and its reason.</summary>
/// <param name="Outcome">What the check decided.</param>
/// <param name="Reason">Why, for a skip or a failure; <see langword="null"/> for <see cref="RouterLabOutcome.Run"/>.</param>
internal sealed record RouterLabVerdict(RouterLabOutcome Outcome, string? Reason);

/// <summary>
/// The environment check that runs before a router lab of the live tier is deployed: the skip-vs-fail rule of <c>docs/dev/containerlab/testing.md</c> section 11.2, applied before the deploy.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>No Docker engine answers: <see cref="RouterLabOutcome.Skip"/>, with the reason of the engine probe.</item>
/// <item>An engine answers and the kernel is a WSL kernel, but <c>TESTCONTAINERS_HOST_OVERRIDE</c> is not set: <see cref="RouterLabOutcome.Fail"/> at once, with the hint. On Rancher Desktop/WSL2 the variable
/// is required; without it the resource reaper's initialization times out after 60 s, which is a container start failure and so a failure of every test anyway.</item>
/// <item>Otherwise <see cref="RouterLabOutcome.Run"/>.</item>
/// </list>
/// </remarks>
internal static class RouterLabPrecheck
{
	/// <summary>The environment variable that points Testcontainers at the address its containers are reached on.</summary>
	internal const string HOST_OVERRIDE_VARIABLE = "TESTCONTAINERS_HOST_OVERRIDE";

	/// <summary>The kernel release file that names a WSL kernel.</summary>
	internal const string KERNEL_RELEASE_FILE = "/proc/sys/kernel/osrelease";

	/// <summary>Decides whether a router lab is deployed, skipped or failed.</summary>
	/// <param name="engine">The answer of the Docker engine probe.</param>
	/// <param name="kernelRelease">The kernel release of the machine, or <see langword="null"/> when it cannot be read (not Linux).</param>
	/// <param name="hostOverride">The value of <see cref="HOST_OVERRIDE_VARIABLE"/>, or <see langword="null"/> when it is not set.</param>
	/// <returns>The verdict.</returns>
	public static RouterLabVerdict Evaluate(DockerEngineStatus engine, string? kernelRelease, string? hostOverride)
	{
		ArgumentNullException.ThrowIfNull(engine);

		if (!engine.IsAvailable)
		{
			return new RouterLabVerdict(RouterLabOutcome.Skip, engine.Reason ?? "No Docker engine is reachable, so the router labs of the live tier cannot run.");
		}

		if (IsWslKernel(kernelRelease) && string.IsNullOrWhiteSpace(hostOverride))
		{
			return new RouterLabVerdict(
				RouterLabOutcome.Fail,
				$"A Docker engine answers on a WSL kernel ({kernelRelease!.Trim()}) and {HOST_OVERRIDE_VARIABLE} is not set: the resource reaper and the published ports of a lab are not reachable from this process without it, so the deploy would fail. Set {DockerEngineProbe.HOST_OVERRIDE_HINT} in the environment.");
		}

		return new RouterLabVerdict(RouterLabOutcome.Run, null);
	}

	/// <summary>Reads the kernel release of the machine.</summary>
	/// <returns>The text of <see cref="KERNEL_RELEASE_FILE"/>, or <see langword="null"/> when there is none.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A kernel release that cannot be read is not a WSL kernel; the check must not throw.")]
	public static string? ReadKernelRelease()
	{
		try
		{
			return File.Exists(KERNEL_RELEASE_FILE) ? File.ReadAllText(KERNEL_RELEASE_FILE) : null;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return null;
		}
	}

	private static bool IsWslKernel(string? kernelRelease) =>
		kernelRelease is not null && (kernelRelease.Contains("microsoft", StringComparison.OrdinalIgnoreCase) || kernelRelease.Contains("WSL", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// What a <see cref="RouterLab"/> reads from and does to its environment: the Docker engine probe, the kernel release, the environment variables, the deploy, and the serializer the deploy runs under.
/// </summary>
/// <param name="ProbeEngine">Asks whether a Docker engine answers.</param>
/// <param name="ReadKernelRelease">Reads the kernel release of the machine.</param>
/// <param name="GetVariable">Reads an environment variable.</param>
/// <param name="Serialize">Runs the deploy so that no other deploy of this machine runs at the same moment.</param>
/// <param name="Deploy">Deploys a topology.</param>
internal sealed record RouterLabEnvironment(
	Func<CancellationToken, Task<DockerEngineStatus>> ProbeEngine,
	Func<string?> ReadKernelRelease,
	Func<string, string?> GetVariable,
	Func<Func<Task<DeployedContainerLab>>, CancellationToken, Task<DeployedContainerLab>> Serialize,
	Func<ContainerLabTopology, CancellationToken, Task<DeployedContainerLab>> Deploy)
{
	/// <summary>Gets the real environment: the shared engine probe, the kernel release file, the process environment, the machine-wide deploy lock and <see cref="ContainerLabEnvironment.DeployAsync"/> with the default options of the lab library.</summary>
	public static RouterLabEnvironment Default { get; } = new(
		DockerEngineProbe.CheckAsync,
		RouterLabPrecheck.ReadKernelRelease,
		Environment.GetEnvironmentVariable,
		static (deploy, cancellationToken) => ContainerLabDeployLock.RunAsync(deploy, cancellationToken),
		static (topology, cancellationToken) => ContainerLabEnvironment.DeployAsync(topology, options: null, cancellationToken));
}
