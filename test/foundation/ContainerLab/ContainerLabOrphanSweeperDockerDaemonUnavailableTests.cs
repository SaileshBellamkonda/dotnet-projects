// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerLab.Docker;

namespace GoldBull.ContainerLab;

/// <summary>
/// Exercises <see cref="ContainerLabOrphanSweeper.SweepOrphansAsync(CancellationToken)"/>'s
/// <see cref="Exceptions.ContainerLabErrorCodes.DOCKER_DAEMON_UNAVAILABLE"/> throw site without needing a real,
/// reachable Docker daemon: the <c>docker</c> runtime is named and <c>DOCKER_HOST</c> points at a socket path that cannot exist, so choosing the
/// runtime or the first container listing fails deterministically, every time, on any machine.
/// </summary>
/// <remarks>
/// <para>
/// Not itself a <c>[Trait("Category","Docker")]</c> test and not gated by the Docker engine probe — it needs
/// no real daemon and always runs as part of this project's normal unit tier.
/// </para>
/// <para>
/// Mutates the process-wide <c>DOCKER_HOST</c> and <c>GB_BERTH_</c> environment variables for the duration of the test (restored in a
/// <c>finally</c> block regardless of outcome), so this class joins the same non-parallelized
/// <see cref="ContainerLabDockerCollectionDefinition"/> collection as every Docker-gated test class in this project
/// — purely so no other test reads or mutates that same environment variable concurrently, never because this test
/// itself needs the real daemon those other tests gate on. This matters most for the Docker engine probe
/// (<c>DockerEngineProbe</c>, called by <see cref="Fixtures.ContainerLabFixture"/> in the collection's classes): it
/// caches its answer per process and keys it by the value of <c>DOCKER_HOST</c>, so even a stray call could not leave a
/// poisoned answer behind, and the shared collection ensures none runs while the variable is changed.
/// </para>
/// </remarks>
[Collection(ContainerLabDockerCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabOrphanSweeperDockerDaemonUnavailableTests
{
	private const string DOCKER_HOST_VARIABLE = "DOCKER_HOST";

	private const string RUNTIME_VARIABLE = "GB_BERTH_RUNTIME";

	private const string BERTH_DOCKER_HOST_VARIABLE = "GB_BERTH_DOCKER_HOST";

	/// <summary>Verifies that an unreachable Docker daemon surfaces as a <c>DOCKER_DAEMON_UNAVAILABLE</c>-coded <see cref="ContainerLabException"/>, not an unwrapped runtime exception.</summary>
	[Fact]
	public async Task SweepOrphansAsync_WithUnreachableDaemon_ThrowsDockerDaemonUnavailable()
	{
		// Arrange
		string? original = Environment.GetEnvironmentVariable(DOCKER_HOST_VARIABLE);
		string? originalRuntime = Environment.GetEnvironmentVariable(RUNTIME_VARIABLE);
		string? originalBerthHost = Environment.GetEnvironmentVariable(BERTH_DOCKER_HOST_VARIABLE);
		Environment.SetEnvironmentVariable(DOCKER_HOST_VARIABLE, "unix:///nonexistent-goldbull-containerlab-test.sock");
		// Another runtime would not read DOCKER_HOST, and would sweep a real engine.
		Environment.SetEnvironmentVariable(RUNTIME_VARIABLE, "docker");
		Environment.SetEnvironmentVariable(BERTH_DOCKER_HOST_VARIABLE, null);

		try
		{
			// Act
			ContainerLabException exception = await Assert.ThrowsAsync<ContainerLabException>(
				() => ContainerLabOrphanSweeper.SweepOrphansAsync(TestContext.Current.CancellationToken));

			// Assert
			Assert.Equal(ContainerLabErrorCodes.DOCKER_DAEMON_UNAVAILABLE, exception.Code);
		}
		finally
		{
			Environment.SetEnvironmentVariable(DOCKER_HOST_VARIABLE, original);
			Environment.SetEnvironmentVariable(RUNTIME_VARIABLE, originalRuntime);
			Environment.SetEnvironmentVariable(BERTH_DOCKER_HOST_VARIABLE, originalBerthHost);
		}
	}
}
