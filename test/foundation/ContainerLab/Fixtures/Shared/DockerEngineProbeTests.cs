// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http;

namespace GoldBull.ContainerLab.Testing;

/// <summary>
/// Hermetic tests of <see cref="DockerEngineProbe"/>: what it reports for an engine that answers, one that refuses and one that hangs, that its answer is cached per <c>DOCKER_HOST</c> value
/// (so a test that changes the variable on purpose cannot leave its answer behind), and that a caller that gives up does not spoil the shared answer. The ping and the endpoint come from
/// the test, so nothing reads the process environment, opens a socket or contacts Docker.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DockerEngineProbeTests
{
	private static readonly TimeSpan _generous = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Verifies that an engine that answers the ping is reported as available, with no reason.
	/// </summary>
	[Fact]
	public async Task ProbeAsync_WhenThePingSucceeds_ReportsAvailable()
	{
		// Arrange
		DockerEngineProbe probe = new(() => "unix:///var/run/docker.sock", _ => Task.CompletedTask, _generous);

		// Act
		DockerEngineStatus status = await probe.ProbeAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.True(status.IsAvailable);
		Assert.Null(status.Reason);
	}

	/// <summary>
	/// Verifies that an engine that refuses the ping is reported as unreachable, and that the reason names the endpoint that was tried, what went wrong and the Testcontainers host setting
	/// for WSL (it is part of every reason).
	/// </summary>
	[Fact]
	public async Task ProbeAsync_WhenThePingThrows_ReportsUnreachableWithTheEndpointTheErrorAndTheHint()
	{
		// Arrange
		DockerEngineProbe probe = new(() => "unix:///nonexistent-goldbull.sock", _ => throw new HttpRequestException("Connection failed."), _generous);

		// Act
		DockerEngineStatus status = await probe.ProbeAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.False(status.IsAvailable);
		Assert.Contains("DOCKER_HOST=unix:///nonexistent-goldbull.sock", status.Reason, StringComparison.Ordinal);
		Assert.Contains("HttpRequestException: Connection failed.", status.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", status.Reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the reason says the default endpoint was used when <c>DOCKER_HOST</c> is not set (null or empty), and still carries the hint.
	/// </summary>
	/// <param name="endpoint">The value of <c>DOCKER_HOST</c>, or <see langword="null"/> when it is not set.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task ProbeAsync_WhenDockerHostIsNotSet_NamesTheDefaultEndpoint(string? endpoint)
	{
		// Arrange
		DockerEngineProbe probe = new(() => endpoint, _ => throw new HttpRequestException("Connection failed."), _generous);

		// Act
		DockerEngineStatus status = await probe.ProbeAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.False(status.IsAvailable);
		Assert.Contains("the default Docker endpoint (DOCKER_HOST is not set)", status.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", status.Reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an engine that never answers is reported as unreachable once the time limit is up, with the reason saying it did not answer in time.
	/// </summary>
	[Fact]
	public async Task ProbeAsync_WhenThePingHangs_ReportsUnreachableAfterTheTimeLimit()
	{
		// Arrange
		DockerEngineProbe probe = new(() => "tcp://203.0.113.1:2375", token => Task.Delay(Timeout.InfiniteTimeSpan, token), TimeSpan.FromMilliseconds(50));

		// Act
		DockerEngineStatus status = await probe.ProbeAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.False(status.IsAvailable);
		Assert.Contains("did not answer within", status.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", status.Reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the engine is pinged once, however often and however concurrently it is asked about: the answer is shared by every test of the process.
	/// </summary>
	[Fact]
	public async Task ProbeAsync_WhenAskedRepeatedlyAndConcurrently_PingsOnce()
	{
		// Arrange
		int pings = 0;
		DockerEngineProbe probe = new(
			() => "unix:///var/run/docker.sock",
			async token =>
			{
				_ = Interlocked.Increment(ref pings);
				await Task.Delay(20, token);
			},
			_generous);

		// Act
		DockerEngineStatus[] statuses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => probe.ProbeAsync(TestContext.Current.CancellationToken)));
		DockerEngineStatus later = await probe.ProbeAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.All(statuses, status => Assert.True(status.IsAvailable));
		Assert.True(later.IsAvailable);
		Assert.Equal(1, pings);
	}

	/// <summary>
	/// Verifies that the answer is cached per <c>DOCKER_HOST</c> value: while the variable points at a socket that cannot exist (as a test of the sweeper does for a moment) the answer is
	/// unreachable, and neither that answer outlives the change nor the answer for the real endpoint is used for it. This is what keeps a poisoned variable from leaving a wrong answer behind.
	/// </summary>
	[Fact]
	public async Task ProbeAsync_WhenDockerHostChanges_AsksAgainAndNeverReusesTheAnswerOfAnotherEndpoint()
	{
		// Arrange
		string? endpoint = "unix:///var/run/docker.sock";
		int pings = 0;
		DockerEngineProbe probe = new(
			() => endpoint,
			_ =>
			{
				pings++;
				return string.Equals(endpoint, "unix:///var/run/docker.sock", StringComparison.Ordinal) ? Task.CompletedTask : Task.FromException(new HttpRequestException("Connection failed."));
			},
			_generous);

		// Act
		DockerEngineStatus real = await probe.ProbeAsync(TestContext.Current.CancellationToken);
		endpoint = "unix:///nonexistent-goldbull.sock";
		DockerEngineStatus poisoned = await probe.ProbeAsync(TestContext.Current.CancellationToken);
		endpoint = "unix:///var/run/docker.sock";
		DockerEngineStatus restored = await probe.ProbeAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.True(real.IsAvailable);
		Assert.False(poisoned.IsAvailable);
		Assert.True(restored.IsAvailable);
		Assert.Equal(2, pings);
	}

	/// <summary>
	/// Verifies that a caller that gives up waiting does not cancel the check or spoil the answer: the next caller gets the answer of the one check that was made.
	/// </summary>
	[Fact]
	public async Task ProbeAsync_WhenACallerCancelsItsWait_KeepsTheSharedAnswerForTheNextCaller()
	{
		// Arrange
		int pings = 0;
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DockerEngineProbe probe = new(
			() => "unix:///var/run/docker.sock",
			token =>
			{
				_ = Interlocked.Increment(ref pings);
				return gate.Task.WaitAsync(token);
			},
			_generous);
		using CancellationTokenSource impatient = new();
		Task<DockerEngineStatus> abandoned = probe.ProbeAsync(impatient.Token);
		await impatient.CancelAsync();

		// Act
		Exception? cancelled = await Record.ExceptionAsync(() => abandoned);
		Task<DockerEngineStatus> next = probe.ProbeAsync(TestContext.Current.CancellationToken);
		gate.SetResult();
		DockerEngineStatus status = await next;

		// Assert
		Assert.IsAssignableFrom<OperationCanceledException>(cancelled);
		Assert.True(status.IsAvailable);
		Assert.Equal(1, pings);
	}

	/// <summary>
	/// Verifies that the construction rejects missing parts.
	/// </summary>
	[Fact]
	public void Constructor_WithMissingParts_Throws()
	{
		// Arrange / Act / Assert
		Assert.Throws<ArgumentNullException>(() => new DockerEngineProbe(null!, _ => Task.CompletedTask, _generous));
		Assert.Throws<ArgumentNullException>(() => new DockerEngineProbe(() => null, null!, _generous));
	}
}
