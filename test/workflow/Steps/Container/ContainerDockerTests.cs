// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Docker.DotNet;
using Docker.DotNet.Models;

namespace GoldBull.Workflow.Steps.Container;

/// <summary>The step on a real engine. Every case removes its container.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerDockerTests
{
	private const string IMAGE = "alpine:3.22";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// The step does not pull: Berth brings the image to the engine with a container of its own, which is removed at once
	private static async Task<ContainerStepsHost> HostAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(Token).ConfigureAwait(false);
		Assert.SkipWhen(!engine.IsAvailable, engine.Reason ?? string.Empty);

		GoldBull.Berth.Containers.IContainer pulled = new GoldBull.Berth.Builders.ContainerBuilder(IMAGE).WithEntrypoint("true").Build();
		await using (pulled.ConfigureAwait(false))
		{
			await pulled.StartAsync(Token).ConfigureAwait(false);
		}

		return new ContainerStepsHost(static options => options.AllowedImages.Add(new ContainerImageOptions { Image = IMAGE }), engine: true);
	}

	private static ContainerRunRequestV1 Run(string script, string? key = null) => new()
	{
		Image = IMAGE,
		Key = key ?? Guid.NewGuid().ToString("N"),
		Command = ["sh", "-c", script],
	};

	private static async Task<int> LeftAsync()
	{
		using DockerClient client = new DockerClientBuilder().Build();
		IList<ContainerListResponse> left = await client.Containers
			.ListContainersAsync(
				new ContainersListParameters
				{
					All = true,
					Filters = new Dictionary<string, IDictionary<string, bool>> { ["label"] = new Dictionary<string, bool> { [ContainerSteps.RUN_LABEL] = true } },
				},
				Token)
			.ConfigureAwait(false);
		return left.Count;
	}

	[Fact]
	public async Task ARun_ReturnsItsExitCodeAndBothStreams_AndIsIsolated()
	{
		using ContainerStepsHost host = await HostAsync();

		ContainerRunResultV1 result = await host.RunAsync(Run(
			"echo out $X; echo err >&2; ls /sys/class/net; grep -E 'NoNewPrivs|CapEff' /proc/self/status; exit 4")
			with
		{ Environment = new Dictionary<string, string> { ["X"] = "value" } });

		Assert.Equal(4, result.ExitCode);
		Assert.Contains("out value", result.Logs, StringComparison.Ordinal);
		Assert.Contains("err", result.Logs, StringComparison.Ordinal);
		Assert.DoesNotContain("eth0", result.Logs, StringComparison.Ordinal);
		Assert.Contains("NoNewPrivs:\t1", result.Logs, StringComparison.Ordinal);
		Assert.Contains("CapEff:\t0000000000000000", result.Logs, StringComparison.Ordinal);
		Assert.Equal(0, await LeftAsync());
	}

	[Fact]
	public async Task ARunThatTakesTooLong_IsStoppedAndRemoved()
	{
		using ContainerStepsHost host = await HostAsync();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(Run("sleep 300") with { Timeout = TimeSpan.FromSeconds(2) }));

		Assert.Equal(0, await LeftAsync());
	}

	[Fact]
	public async Task ACancelledRun_IsStoppedAndRemoved()
	{
		using ContainerStepsHost host = await HostAsync();
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
		stop.CancelAfter(TimeSpan.FromSeconds(3));

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.RunAsync(Run("sleep 300"), stop.Token));

		Assert.Equal(0, await LeftAsync());
	}

	[Fact]
	public async Task ARepeatWhileTheRunLasts_WaitsForIt_AndAnotherCommandFails()
	{
		using ContainerStepsHost host = await HostAsync();
		string key = Guid.NewGuid().ToString("N");
		ContainerRunRequestV1 request = Run("sleep 5; cat /proc/sys/kernel/random/uuid", key);

		Task<ContainerRunResultV1> first = host.RunAsync(request);
		await Task.Delay(TimeSpan.FromSeconds(2), Token);
		Task<ContainerRunResultV1> second = host.RunAsync(request);
		StepFailureException other = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(Run("id", key)));
		// The one that waited can remove the container before the creator has read it: either of them succeeds
		ContainerRunResultV1 one = await (await Task.WhenAny(first, second).ConfigureAwait(true)).ConfigureAwait(true);

		Assert.Contains("another", other.Message, StringComparison.Ordinal);
		try
		{
			Assert.All(await Task.WhenAll(first, second).ConfigureAwait(true), result => Assert.Equal(one.Logs, result.Logs));
		}
		catch (StepFailureException failure)
		{
			// The first removed the container before the second had read its logs; it does not run again
			Assert.True(failure.FailureDetails?.IsNonRetriable);
		}

		Assert.Equal(0, await LeftAsync());
	}
}
