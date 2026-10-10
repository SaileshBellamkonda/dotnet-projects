// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerLab.Docker;

namespace GoldBull.ContainerLab;

/// <summary>
/// Exercises <see cref="ContainerLabOrphanSweeper.SweepOrphansAsync(CancellationToken)"/>'s
/// <see cref="Exceptions.ContainerLabErrorCodes.DOCKER_DAEMON_UNAVAILABLE"/> throw site without needing a real,
/// reachable Docker daemon: pointing <c>DOCKER_HOST</c> at a socket path that cannot exist makes the Docker client
/// creation or the first container listing fail deterministically, every time, on any machine.
/// </summary>
/// <remarks>
/// <para>
/// Not itself a <c>[Trait("Category","Docker")]</c> test and not gated by the Docker engine probe — it needs
/// no real daemon and always runs as part of this project's normal unit tier.
/// </para>
/// <para>
/// Mutates the process-wide <c>DOCKER_HOST</c> environment variable for the duration of the test (restored in a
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

	/// <summary>Verifies that an unreachable Docker daemon surfaces as a <c>DOCKER_DAEMON_UNAVAILABLE</c>-coded <see cref="ContainerLabException"/>, not an unwrapped <c>Docker.DotNet</c> exception.</summary>
	[Fact]
	public async Task SweepOrphansAsync_WithUnreachableDaemon_ThrowsDockerDaemonUnavailable()
	{
		// Arrange
		string? original = Environment.GetEnvironmentVariable(DOCKER_HOST_VARIABLE);
		Environment.SetEnvironmentVariable(DOCKER_HOST_VARIABLE, "unix:///nonexistent-goldbull-containerlab-test.sock");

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
		}
	}
}
