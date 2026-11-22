// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Unit tests of the commit-model safety of the configuration steps over a <see cref="FakeNetTillerClient"/>: the push guard, the
/// standalone commit, the commit timeout, and the unknown commit outcome, using the real Core driver registry to tell each device
/// type's commit model.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerCommitSafetyTests
{
	private static readonly string[] _lines = ["interface Gi0/1", "description uplink"];

	private static async Task<StepFailureException> ThrowsFailureAsync(Func<Task> action)
		=> await Assert.ThrowsAsync<StepFailureException>(action).ConfigureAwait(true);

	private static NetTillerConfigSteps Configs(FakeNetTillerClient client, string deviceType, TimeProvider? timeProvider = null, Action<NetTillerStepOptions>? configure = null)
		=> TestHarness.Configs(client, TestHarness.StepOptions(configure), TestHarness.CoreOptions(o => o.DeviceType = deviceType), timeProvider);

	#region Push guard

	/// <summary>
	/// Verifies that a push with a commit is sent as requested on every commit-model platform, carrying the comment and the commit timeout.
	/// </summary>
	/// <param name="deviceType">The commit-model device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	public async Task SendConfigV2Async_WithCommitAfter_IsSentWithTheCommitTimeout(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Task.FromResult(new ConfigResult { Output = "ok", Committed = true }) };
		NetTillerConfigSteps steps = Configs(client, deviceType);
		DeviceConfigRequestV2 request = new(_lines)
		{
			Options = DeviceConfigOptions.CommitAfter,
			CommitComment = "change 4711",
			CommitTimeout = TimeSpan.FromMinutes(5),
		};

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Applied);
		Assert.True(result.Committed);
		ConfigOptions options = Assert.Single(client.Configs).Options!;
		Assert.True(options.CommitAfter);
		Assert.Equal("change 4711", options.CommitComment);
		Assert.Equal(TimeSpan.FromMinutes(5), options.CommitTimeout);
	}

	/// <summary>
	/// Verifies that platforms without a commit model are not guarded, and that without a commit request the commit timeout is
	/// absent from the Core options.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_OnAPlatformWithoutACommitModel_IsNotGuarded()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = Configs(client, "cisco_ios");

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Applied);
		Assert.Null(Assert.Single(client.Configs).Options!.CommitTimeout);
	}

	/// <summary>
	/// Verifies that a device type the registry does not know is not judged by the guard (Core reports it when it connects).
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WithAnUnregisteredDeviceType_LeavesItToCore()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = Configs(client, "not_a_registered_platform");

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Applied);
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a negative commit timeout is rejected as a non-retriable <c>Unsupported</c> failure before anything is sent.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WithANegativeCommitTimeout_FailsUnsupportedBeforeAnythingIsSent()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = Configs(client, "juniper_junos");

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter, CommitTimeout = TimeSpan.FromSeconds(-1) }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Unsupported] The commit timeout must not be negative (zero means no limit).", failure.Message);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Empty(client.Configs);
	}

	#endregion

	#region Unknown commit outcome

	/// <summary>
	/// Verifies that a commit the device never confirmed fails the step with the non-retriable <c>CommitOutcomeUnknown</c> code, that the
	/// rollback lines are not sent into the uncertain session, and that device output stays out of the reason.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenTheCommitOutcomeIsUnknown_FailsNonRetriableWithoutRollback()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceCommitOutcomeUnknownException("The commit was sent, but the device did not report its outcome within the commit timeout.")
			{
				PartialOutput = "router-secret-banner",
			},
		};
		NetTillerConfigSteps steps = Configs(client, "cisco_xr");
		DeviceConfigRequestV2 request = new(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = ["no description"] };

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommitOutcomeUnknown] ", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("router-secret-banner", failure.Message, StringComparison.Ordinal);
		Assert.Equal(typeof(DeviceCommitOutcomeUnknownException).FullName, failure.FailureDetails?.ErrorType);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a rollback on a platform without a commit model is reported as done, as before.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RollbackWithoutACommitModel_IsReportedAsRolledBack()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1
				? throw new DeviceConfigException("rejected") { Command = "bogus", MatchedError = "% Invalid input" }
				: Task.FromResult(new ConfigResult { Output = "ok" }),
		};
		NetTillerConfigSteps steps = Configs(client, "cisco_ios");

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = ["no description"] }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.RolledBack);
		Assert.Null(result.RollbackError);
	}

	/// <summary>
	/// Verifies that the step timeout elapsing while a commit is in flight is an unknown outcome, not a retriable timeout.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenTheStepTimesOutDuringACommit_FailsWithCommitOutcomeUnknown()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, "juniper_junos", time, o => o.StepTimeout = TimeSpan.FromMinutes(5));

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter }, TestContext.Current.CancellationToken);
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommitOutcomeUnknown] [NT:Rollback=Unknown] [NT:Partial=Yes] The step exceeded its timeout of 00:05:00 while a commit was requested", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
	}

	/// <summary>
	/// Verifies that the same timeout without a commit stays a retriable <c>Timeout</c>.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenTheStepTimesOutWithoutACommit_StaysATimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, "cisco_ios", time, o => o.StepTimeout = TimeSpan.FromMinutes(5));

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout] [NT:Rollback=Unknown] [NT:Partial=Yes] ", failure.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
	}

	#endregion

	#region Standalone commit

	/// <summary>
	/// Verifies that a standalone commit stays valid on a shared candidate, carrying the comment and the commit timeout.
	/// </summary>
	/// <param name="deviceType">The shared-candidate device type.</param>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	public async Task CommitConfigV2Async_OnASharedCandidate_CommitsWithTheTimeout(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Task.FromResult(new ConfigResult { Output = string.Empty, Committed = true, Duration = TimeSpan.FromSeconds(3) }) };
		NetTillerConfigSteps steps = Configs(client, deviceType);

		// Act
		DeviceConfigCommitResultV2 result = await steps.CommitConfigV2Async(new DeviceConfigCommitRequestV2 { Comment = "nightly", CommitTimeout = TimeSpan.FromMinutes(4) }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Committed);
		(_, IReadOnlyList<string> lines, ConfigOptions? options) = Assert.Single(client.Configs);
		Assert.Empty(lines);
		Assert.True(options!.CommitAfter);
		Assert.Equal("nightly", options.CommitComment);
		Assert.Equal(TimeSpan.FromMinutes(4), options.CommitTimeout);
	}

	/// <summary>
	/// Verifies that a commit the device never confirmed fails the standalone commit with the non-retriable unknown-outcome code.
	/// </summary>
	[Fact]
	public async Task CommitConfigV2Async_WhenTheCommitOutcomeIsUnknown_FailsNonRetriable()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw new DeviceCommitOutcomeUnknownException("The commit was sent, but the device did not report its outcome.") };
		NetTillerConfigSteps steps = Configs(client, "juniper_junos");

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.CommitConfigV2Async(new DeviceConfigCommitRequestV2(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommitOutcomeUnknown] ", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that the step timeout elapsing during a standalone commit is an unknown outcome.
	/// </summary>
	[Fact]
	public async Task CommitConfigV2Async_WhenTheStepTimesOut_FailsWithCommitOutcomeUnknown()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, "paloalto_panos", time, o => o.StepTimeout = TimeSpan.FromMinutes(2));

		// Act
		Task<DeviceConfigCommitResultV2> running = steps.CommitConfigV2Async(new DeviceConfigCommitRequestV2(), TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(2));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommitOutcomeUnknown] [NT:Rollback=Unknown] The step exceeded its timeout of 00:02:00", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a negative commit timeout is rejected as an argument error before anything is sent.
	/// </summary>
	[Fact]
	public async Task CommitConfigV2Async_WithANegativeCommitTimeout_FailsUnsupportedBeforeAnythingIsSent()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = Configs(client, "juniper_junos");

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.CommitConfigV2Async(new DeviceConfigCommitRequestV2 { CommitTimeout = TimeSpan.FromMilliseconds(-1) }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported] ", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Empty(client.Configs);
	}

	#endregion
}
