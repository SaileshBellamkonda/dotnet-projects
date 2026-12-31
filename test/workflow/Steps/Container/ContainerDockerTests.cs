// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text.Json;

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
	private static async Task<string?> RefusalOfTheDefaultAsync(string key)
	{
		using ContainerStepsHost host = CreateHost(allowSwap: false);
		try
		{
			_ = await host.RunAsync(Run("true", key)).ConfigureAwait(false);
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
		return CreateHost(await RefusalOfTheDefaultAsync(NewKey()).ConfigureAwait(false) is not null);
	}

	private static string NewKey() => Guid.NewGuid().ToString("N");

	private static ContainerRunRequestV1 Run(string script, string key) => new()
	{
		Image = IMAGE,
		Key = key,
		Command = ["sh", "-c", script],
	};

	// The name that the step gives the container of a key, under the default options and the instance of the host. Only this test's own
	// containers are looked at, so that other runs on the same engine do not count.
	private static string NameOf(string key)
		=> "gb-run-" + Convert.ToHexStringLower(SHA256.HashData(
			JsonSerializer.SerializeToUtf8Bytes([string.Empty, "test", key], ContainerJsonContext.Default.StringArray)))[..40];

	// The state of the container of a key, or null where there is none
	private static async Task<string?> StateAsync(string key, CancellationToken cancellationToken)
	{
		try
		{
			return (await new DockerRuntime().Containers.InspectAsync(NameOf(key), cancellationToken).ConfigureAwait(false)).State?.Status;
		}
		catch (DockerContainerNotFoundException)
		{
			return null;
		}
	}

	private static async Task WaitUntilRunningAsync(string key)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(Token);
		deadline.CancelAfter(TimeSpan.FromMinutes(1));
		while (await StateAsync(key, deadline.Token).ConfigureAwait(false) != "running")
		{
			await Task.Delay(TimeSpan.FromMilliseconds(100), deadline.Token).ConfigureAwait(false);
		}
	}

	[Fact]
	public async Task ARun_ReturnsItsExitCodeAndBothStreams_AndIsIsolated()
	{
		using ContainerStepsHost host = await HostAsync();

		string key = NewKey();

		ContainerRunResultV1 result = await host.RunAsync(Run(
			"echo out $X; echo err >&2; ls /sys/class/net; grep -E 'NoNewPrivs|CapEff' /proc/self/status; exit 4", key)
			with
		{ Environment = new Dictionary<string, string> { ["X"] = "value" } });

		Assert.Equal(4, result.ExitCode);
		Assert.Contains("out value", result.Logs, StringComparison.Ordinal);
		Assert.Contains("err", result.Logs, StringComparison.Ordinal);
		Assert.DoesNotContain("eth0", result.Logs, StringComparison.Ordinal);
		Assert.Contains("NoNewPrivs:\t1", result.Logs, StringComparison.Ordinal);
		Assert.Contains("CapEff:\t0000000000000000", result.Logs, StringComparison.Ordinal);
		Assert.Null(await StateAsync(key, Token));
	}

	[Fact]
	public async Task AnEngineThatCannotLimitSwap_IsRefused_AndKeepsNoContainer()
	{
		await PullAsync();

		string key = NewKey();

		string? refusal = await RefusalOfTheDefaultAsync(key);

		Assert.SkipWhen(refusal is null, "The engine limits swap.");
		Assert.Contains("ContainerStepOptions.AllowSwap", refusal, StringComparison.Ordinal);
		Assert.Null(await StateAsync(key, Token));
	}

	[Fact]
	public async Task ARunThatTakesTooLong_IsStoppedAndRemoved()
	{
		using ContainerStepsHost host = await HostAsync();

		string key = NewKey();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(Run("sleep 300", key) with { Timeout = TimeSpan.FromSeconds(2) }));

		Assert.Null(await StateAsync(key, Token));
	}

	[Fact]
	public async Task ACancelledRun_IsStoppedAndRemoved()
	{
		using ContainerStepsHost host = await HostAsync();
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
		string key = NewKey();

		Task<ContainerRunResultV1> run = host.RunAsync(Run("sleep 300", key), stop.Token);
		await WaitUntilRunningAsync(key);
		await stop.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
		Assert.Null(await StateAsync(key, Token));
	}

	[Fact]
	public async Task ARepeatWhileTheRunLasts_WaitsForIt_AndAnotherCommandFails()
	{
		using ContainerStepsHost host = await HostAsync();
		string key = NewKey();
		ContainerRunRequestV1 request = Run("sleep 10; cat /proc/sys/kernel/random/uuid", key);

		Task<ContainerRunResultV1> first = host.RunAsync(request);
		await WaitUntilRunningAsync(key);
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

		Assert.Null(await StateAsync(key, Token));
	}
}
