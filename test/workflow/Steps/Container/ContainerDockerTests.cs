// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container;

/// <summary>The step on a real engine. Every case removes its container.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerDockerTests
{
	private const string IMAGE = "alpine:3.22";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static async Task<bool> HasEngineAsync()
	{
		try
		{
			return !await new DockerRuntime().System.IsWindowsEngineAsync(Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is DockerApiException or System.ComponentModel.Win32Exception)
		{
			return false;
		}
	}

	// The step does not pull: Berth brings the image to the engine with a container of its own, which is removed at once
	private static async Task PullAsync()
	{
		Assert.SkipWhen(!await HasEngineAsync().ConfigureAwait(false), "No Docker engine answers the docker command.");

		GoldBull.Berth.Containers.IContainer pulled = new GoldBull.Berth.Builders.ContainerBuilder(IMAGE).WithEntrypoint("true").Build();
		await using (pulled.ConfigureAwait(false))
		{
			await pulled.StartAsync(Token).ConfigureAwait(false);
		}
	}

	private static ContainerStepsHost CreateHost(bool allowSwap)
		=> new(
			options =>
			{
				options.AllowedImages.Add(new ContainerImageOptions { Image = IMAGE });
				options.AllowSwap = allowSwap;
			},
			engine: true);

	// Why the default options are refused: the engine cannot limit swap, as some kernels cannot; null where it can
	private static async Task<string?> RefusalOfTheDefaultAsync()
	{
		using ContainerStepsHost host = CreateHost(allowSwap: false);
		try
		{
			_ = await host.RunAsync(Run("true")).ConfigureAwait(false);
			return null;
		}
		catch (StepFailureException failure) when (failure.Message.Contains("HostConfig.MemorySwap", StringComparison.Ordinal))
		{
			return failure.Message;
		}
	}

	// Allows swap only where the engine cannot limit it, so that the limit is tested where it can
	private static async Task<ContainerStepsHost> HostAsync()
	{
		await PullAsync().ConfigureAwait(false);
		return CreateHost(await RefusalOfTheDefaultAsync().ConfigureAwait(false) is not null);
	}

	private static ContainerRunRequestV1 Run(string script, string? key = null) => new()
	{
		Image = IMAGE,
		Key = key ?? Guid.NewGuid().ToString("N"),
		Command = ["sh", "-c", script],
	};

	private static async Task<int> LeftAsync()
		=> (await new DockerRuntime().Containers.ListAsync(new FilterByProperty().Add("label", ContainerSteps.RUN_LABEL), Token).ConfigureAwait(false)).Count;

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
	public async Task AnEngineThatCannotLimitSwap_IsRefused_AndKeepsNoContainer()
	{
		await PullAsync();

		string? refusal = await RefusalOfTheDefaultAsync();

		Assert.SkipWhen(refusal is null, "The engine limits swap.");
		Assert.Contains("ContainerStepOptions.AllowSwap", refusal!, StringComparison.Ordinal);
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
