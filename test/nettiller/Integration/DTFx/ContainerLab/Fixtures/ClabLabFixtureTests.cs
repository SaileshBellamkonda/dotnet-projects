// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http;

using GoldBull.ContainerLab.Testing;

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// Hermetic tests of how <see cref="ClabLabFixture"/> tells a skip from a failure and shares one deployment: no Docker engine is a skip, a lab that cannot be deployed or prepared on an engine that answers is a failure for every
/// test, a skip raised while building the topology stays a skip, and the lab is deployed at most once. The engine probe and the deploy are supplied by the test, so nothing contacts Docker.
/// </summary>
/// <remarks>The success path (a real lab handed to every test, torn down at the end) is covered by the live lab test classes; a <see cref="DeployedContainerLab"/> cannot be built without a real deployment.</remarks>
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClabLabFixtureTests
{
	private static Task<DockerEngineStatus> EngineAvailable(CancellationToken cancellationToken) => Task.FromResult(DockerEngineStatus.Available());

	/// <summary>Runs an action and returns what it threw. Unlike <c>Record.ExceptionAsync</c>, a skip is returned too (the runner would otherwise report the whole test as skipped).</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The helper exists to hand whatever the fixture throws, a skip included, back to the test for inspection.")]
	private static async Task<Exception?> CaptureAsync(Func<Task> action)
	{
		try
		{
			await action();
			return null;
		}
		catch (Exception ex)
		{
			return ex;
		}
	}

	private static Task<DockerEngineStatus> NoEngine(CancellationToken cancellationToken) =>
		new DockerEngineProbe(() => "unix:///nonexistent-goldbull.sock", _ => throw new HttpRequestException("Connection failed."), TimeSpan.FromSeconds(5)).ProbeAsync(cancellationToken);

	/// <summary>Verifies that a machine with no Docker engine skips the test with the probe's reason (naming the Testcontainers host setting for WSL) and never builds a topology or deploys.</summary>
	[Fact]
	public async Task RequireAsync_WhenNoDockerEngineAnswers_SkipsWithoutDeploying()
	{
		// Arrange
		await using FakeLab fixture = new(NoEngine, (_, _) => throw new InvalidOperationException("must not deploy"));

		// Act
		Exception? outcome = await CaptureAsync(fixture.RequireAsync);

		// Assert
		SkipException skip = Assert.IsType<SkipException>(outcome);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", skip.Message, StringComparison.Ordinal);
		Assert.Equal(0, fixture.TopologyBuilds);
	}

	/// <summary>
	/// Verifies that a lab that cannot be deployed although the engine answers FAILS the test (never skips it), that the failure names the lab, the error and the Testcontainers host setting for WSL, keeps the original exception
	/// as its inner exception, and that every later test gets the same failure without another deploy attempt.
	/// </summary>
	[Fact]
	public async Task RequireAsync_WhenTheEngineAnswersButTheDeployFails_FailsEveryTestWithoutRedeploying()
	{
		// Arrange
		int deploys = 0;
		ContainerLabException error = ContainerLabException.Create(ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE, "The helper container could not be started.");
		await using FakeLab fixture = new(
			EngineAvailable,
			(ContainerLabTopology _, CancellationToken _) =>
			{
				deploys++;
				throw error;
			});

		// Act
		Exception? first = await CaptureAsync(fixture.RequireAsync);
		Exception? second = await CaptureAsync(fixture.RequireAsync);

		// Assert
		XunitException failure = Assert.IsAssignableFrom<XunitException>(first);
		Assert.IsNotType<SkipException>(first);
		Assert.Contains(nameof(FakeLab), failure.Message, StringComparison.Ordinal);
		Assert.Contains("The helper container could not be started.", failure.Message, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", failure.Message, StringComparison.Ordinal);
		Assert.Same(error, failure.InnerException);
		Assert.Same(first, second);
		Assert.Equal(1, deploys);
		Assert.Equal(1, fixture.TopologyBuilds);
	}

	/// <summary>
	/// Verifies that a skip raised while building the topology (an image the registry denies) stays a skip, for every test, and that no deploy is attempted.
	/// </summary>
	[Fact]
	public async Task RequireAsync_WhenBuildingTheTopologySkips_StaysASkip()
	{
		// Arrange
		await using FakeLab fixture = new(EngineAvailable, (_, _) => throw new InvalidOperationException("must not deploy")) { SkipReason = "the image cannot be pulled" };

		// Act
		Exception? first = await CaptureAsync(fixture.RequireAsync);
		Exception? second = await CaptureAsync(fixture.RequireAsync);

		// Assert
		Assert.IsType<SkipException>(first);
		Assert.IsType<SkipException>(second);
		Assert.Contains("the image cannot be pulled", first.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a subclass that overrides neither topology method fails with a message that says what to override, rather than a bare exception.
	/// </summary>
	[Fact]
	public async Task RequireAsync_WhenNoTopologyIsDefined_FailsNamingTheMethodsToOverride()
	{
		// Arrange
		await using FakeLab fixture = new(EngineAvailable, (_, _) => throw new InvalidOperationException("must not deploy")) { DefineNoTopology = true };

		// Act
		Exception? outcome = await CaptureAsync(fixture.RequireAsync);

		// Assert
		Assert.NotNull(outcome);
		Assert.Contains("must override BuildTopology or BuildTopologyAsync", outcome.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that concurrent first calls share one attempt: the topology is built and deployed once however many tests ask at the same time.
	/// </summary>
	[Fact]
	public async Task RequireAsync_WhenAskedConcurrently_DeploysOnce()
	{
		// Arrange
		int deploys = 0;
		await using FakeLab fixture = new(
			EngineAvailable,
			async Task<DeployedContainerLab> (ContainerLabTopology topology, CancellationToken token) =>
			{
				_ = Interlocked.Increment(ref deploys);
				await Task.Delay(100, token);
				throw new InvalidOperationException("deploy failed");
			});

		// Act
		Exception?[] outcomes = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CaptureAsync(() => fixture.RequireAsync())));

		// Assert
		Assert.All(outcomes, outcome => Assert.IsAssignableFrom<XunitException>(outcome));
		Assert.Equal(1, deploys);
	}

	/// <summary>
	/// Verifies that disposing a fixture that never deployed does nothing, however often it is disposed, and that the construction rejects missing parts.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenNothingWasDeployed_IsHarmless()
	{
		// Arrange
		FakeLab fixture = new(EngineAvailable, (_, _) => throw new InvalidOperationException("must not deploy"));

		// Act
		await fixture.DisposeAsync();
		await fixture.DisposeAsync();

		// Assert
		Assert.Equal(0, fixture.TopologyBuilds);
		Assert.Throws<ArgumentNullException>(() => new FakeLab(null!, (_, _) => throw new InvalidOperationException()));
		Assert.Throws<ArgumentNullException>(() => new FakeLab(EngineAvailable, null!));
	}

	private sealed class FakeLab(Func<CancellationToken, Task<DockerEngineStatus>> engineProbe, Func<ContainerLabTopology, CancellationToken, Task<DeployedContainerLab>> deploy) : ClabLabFixture(engineProbe, deploy)
	{
		public int TopologyBuilds { get; private set; }

		public string? SkipReason { get; init; }

		public bool DefineNoTopology { get; init; }

		protected override ContainerLabTopology BuildTopology()
		{
			if (DefineNoTopology)
			{
				return base.BuildTopology();
			}

			TopologyBuilds++;
			return ContainerLabTopologyBuilder.Create("clab-nt-fake").AddAlpineNode("n1").Build();
		}

		protected override Task<ContainerLabTopology> BuildTopologyAsync(CancellationToken cancellationToken)
		{
			if (SkipReason is not null)
			{
				Assert.Skip(SkipReason);
			}

			return base.BuildTopologyAsync(cancellationToken);
		}
	}
}
