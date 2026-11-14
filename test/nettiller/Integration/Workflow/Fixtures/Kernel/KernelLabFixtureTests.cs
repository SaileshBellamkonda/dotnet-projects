// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerLab;

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// Hermetic tests of how <see cref="KernelLabFixture"/> tells a skip from a failure and shares one deployment (no Docker engine is a skip; a lab that cannot be deployed on an engine that answers is a failure for
/// every test; nothing is deployed until a test asks; the lab is deployed at most once and torn down once), of the topology it declares and of the link count the live classes need.
/// </summary>
/// <remarks>The success path with a real lab is covered by the live classes: a <see cref="DeployedContainerLab"/> cannot be built without a real deployment, so the deploy delegate hands back a fake kernel.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KernelLabFixtureTests
{
	private static Task<DockerEngineStatus> EngineAvailable(CancellationToken cancellationToken) => Task.FromResult(DockerEngineStatus.Available());

	private static Task<DockerEngineStatus> NoEngine(CancellationToken cancellationToken) =>
		Task.FromResult(DockerEngineStatus.Unreachable("no Docker engine answers; if one is running, set TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1"));

	private static KernelLabHandle FakeLab(Action? onDispose = null) =>
		new(FakeIpKernel.Lab(2).AsLab(2), () =>
		{
			onDispose?.Invoke();
			return ValueTask.CompletedTask;
		});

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

	/// <summary>Verifies that a machine with no Docker engine skips the test with the probe's reason (which names the Testcontainers host setting for WSL) and never deploys.</summary>
	[Fact]
	public async Task RequireAsync_WhenNoDockerEngineAnswers_SkipsWithoutDeploying()
	{
		// Arrange
		int deploys = 0;
		await using KernelLabFixture fixture = new(NoEngine, _ =>
		{
			deploys++;
			return Task.FromResult(FakeLab());
		});

		// Act
		Exception? outcome = await CaptureAsync(fixture.RequireAsync);

		// Assert
		SkipException skip = Assert.IsType<SkipException>(outcome);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", skip.Message, StringComparison.Ordinal);
		Assert.Equal(0, deploys);
	}

	/// <summary>
	/// Verifies that a lab that cannot be deployed although the engine answers FAILS the test (never skips it), that the failure names the error and the Testcontainers host setting for WSL and keeps the
	/// original exception, and that every later test gets the same failure without another deploy attempt.
	/// </summary>
	[Fact]
	public async Task RequireAsync_WhenTheEngineAnswersButTheDeployFails_FailsEveryTestWithoutRedeploying()
	{
		// Arrange
		int deploys = 0;
		InvalidOperationException error = new("the helper container could not be started");
		await using KernelLabFixture fixture = new(EngineAvailable, _ =>
		{
			deploys++;
			throw error;
		});

		// Act
		Exception? first = await CaptureAsync(fixture.RequireAsync);
		Exception? second = await CaptureAsync(fixture.RequireAsync);

		// Assert
		Assert.IsNotType<SkipException>(first);
		XunitException failure = Assert.IsType<XunitException>(first);
		Assert.Contains("the helper container could not be started", failure.Message, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", failure.Message, StringComparison.Ordinal);
		Assert.Same(error, failure.InnerException);
		Assert.IsType<XunitException>(second);
		Assert.Equal(1, deploys);
	}

	/// <summary>Verifies that a deploy that is cancelled by the deploy deadline is a failure that says so, and not a skip.</summary>
	[Fact]
	public async Task RequireAsync_WhenTheDeployIsCancelled_FailsNamingTheDeadline()
	{
		// Arrange
		await using KernelLabFixture fixture = new(EngineAvailable, _ => throw new OperationCanceledException());

		// Act
		Exception? outcome = await CaptureAsync(fixture.RequireAsync);

		// Assert
		XunitException failure = Assert.IsType<XunitException>(outcome);
		Assert.Contains("did not finish within", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a skip raised by the deploy stays a skip.</summary>
	[Fact]
	public async Task RequireAsync_WhenTheDeploySkips_StaysASkip()
	{
		// Arrange
		await using KernelLabFixture fixture = new(EngineAvailable, async token =>
		{
			Assert.Skip("the image cannot be pulled");
			return await Task.FromResult(FakeLab());
		});

		// Act
		Exception? outcome = await CaptureAsync(fixture.RequireAsync);

		// Assert
		Assert.IsType<SkipException>(outcome);
	}

	/// <summary>Verifies that every test gets the one lab, that it is deployed once however many ask at the same time, and that it is torn down once when the fixture is disposed.</summary>
	[Fact]
	public async Task RequireAsync_SharesOneLabAndTearsItDownOnce()
	{
		// Arrange
		int deploys = 0;
		int disposals = 0;
		KernelLabFixture fixture = new(EngineAvailable, token =>
		{
			_ = Interlocked.Increment(ref deploys);
			return Task.FromResult(FakeLab(() => Interlocked.Increment(ref disposals)));
		});

		// Act
		KernelLab[] labs = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => fixture.RequireAsync(), TestContext.Current.CancellationToken)));
		await fixture.DisposeAsync();
		await fixture.DisposeAsync();

		// Assert
		Assert.All(labs, lab => Assert.Same(labs[0], lab));
		Assert.Equal(1, deploys);
		Assert.Equal(1, disposals);
	}

	/// <summary>Verifies that nothing is probed or deployed until a test asks: a run that filters the Docker tier out never touches Docker.</summary>
	[Fact]
	public async Task InitializeAndDispose_WithoutARequest_TouchNothing()
	{
		// Arrange
		int touched = 0;
		KernelLabFixture fixture = new(
			_ =>
			{
				touched++;
				return EngineAvailable(CancellationToken.None);
			},
			_ =>
			{
				touched++;
				return Task.FromResult(FakeLab());
			});

		// Act
		await fixture.InitializeAsync();
		await fixture.DisposeAsync();

		// Assert
		Assert.Equal(0, touched);
	}

	/// <summary>Verifies the topology: two Alpine nodes with <c>NET_ADMIN</c> and nothing published, joined by the declared number of links <c>n1:ethK</c> to <c>n2:ethK</c>.</summary>
	[Fact]
	public void BuildTopology_DescribesTwoNodesWithNoPublishedPortsAndTheLinks()
	{
		// Arrange / Act
		ContainerLabTopology topology = KernelLabFixture.BuildTopology(3);

		// Assert
		Assert.Equal(["n1", "n2"], topology.Nodes.Keys.Order(StringComparer.Ordinal));
		foreach (ContainerLabNode node in topology.Nodes.Values)
		{
			Assert.Equal("alpine:3.20", node.Image);
			Assert.Equal("linux", node.Kind);
			Assert.Equal(["NET_ADMIN"], node.CapAdd);
			Assert.Empty(node.Ports);
		}

		Assert.Equal(3, topology.Links.Count);
		Assert.Equal(["n1:eth1", "n2:eth1"], topology.Links[0].Endpoints);
		Assert.Equal(["n1:eth3", "n2:eth3"], topology.Links[2].Endpoints);
	}

	/// <summary>
	/// Verifies that the lab declares enough links for the rows of the live classes (one per row) and not many more, because every link costs a fraction of a second of deploy time: the rows are counted
	/// from the classes themselves, so a row added to a live class without raising <c>LINK_COUNT</c> fails here, not as a failure of the last row to run.
	/// </summary>
	[Fact]
	public void LinkCount_CoversEveryRowOfTheLiveClassesWithoutWaste()
	{
		// Arrange
		int rows = 0;
		foreach (Type type in typeof(KernelLabFixture).Assembly.GetTypes().Where(static candidate =>
			candidate.IsClass && !candidate.IsAbstract && candidate.Name.StartsWith("PortDownKernel", StringComparison.Ordinal) && !candidate.Name.StartsWith("PortDownKernelFake", StringComparison.Ordinal)))
		{
			foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
			{
				if (method.GetCustomAttribute<FactAttribute>() is null)
				{
					continue;
				}

				rows += method.GetCustomAttribute<TheoryAttribute>() is null ? 1 : Rows(type, method.GetCustomAttribute<MemberDataAttribute>()?.MemberName);
			}
		}

		// Act & Assert
		Assert.True(rows > 0, "no live row was found");
		Assert.InRange(KernelLabFixture.LINK_COUNT, rows, rows + 8);

		static int Rows(Type type, string? memberName)
		{
			for (Type? current = type; current is not null; current = current.BaseType)
			{
				if (current.GetProperty(memberName ?? string.Empty, BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)?.GetValue(null) is System.Collections.IEnumerable data)
				{
					return data.Cast<object>().Count();
				}
			}

			throw new InvalidOperationException($"{type.Name} has no static data member {memberName}.");
		}
	}
}
