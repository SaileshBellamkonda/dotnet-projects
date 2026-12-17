// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerConfigStepsTests
{
	#region Guard

	/// <summary>
	/// Verifies that a guard whose skip pattern matches skips the push without sending any configuration.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_GuardSkipMatches_SkipsPush()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = " description uplink" }) };
		NetTillerConfigSteps steps = TestHarness.Configs(client);
		DeviceConfigRequestV2 request = new(_lines) { Guard = new DeviceConfigGuardV2("show run interface Gi0/1", SkipIfMatches: "description uplink") };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Skipped);
		Assert.False(result.Applied);
		Assert.False(result.ErrorDetected);
		Assert.Empty(client.Configs);
		Assert.Equal("show run interface Gi0/1", Assert.Single(client.Commands).Command);
	}

	/// <summary>
	/// Verifies that a guard whose skip pattern does not match lets the push proceed.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_GuardSkipDoesNotMatch_AppliesPush()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = " description old" }) };
		NetTillerConfigSteps steps = TestHarness.Configs(client);
		DeviceConfigRequestV2 request = new(_lines) { Guard = new DeviceConfigGuardV2("show run interface Gi0/1", SkipIfMatches: "description uplink") };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.False(result.Skipped);
		Assert.True(result.Applied);
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that an unmet precondition fails without pushing anything.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_GuardRequireUnmet_FailsVerification()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = "interface down" }) };
		NetTillerConfigSteps steps = TestHarness.Configs(client);
		DeviceConfigRequestV2 request = new(_lines) { Guard = new DeviceConfigGuardV2("show interface", RequireMatches: "interface up") };

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:VerifyFailed]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Configs);
	}

	/// <summary>
	/// Verifies that a met precondition lets the push proceed.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_GuardRequireMet_AppliesPush()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = "interface up" }) };
		NetTillerConfigSteps steps = TestHarness.Configs(client);
		DeviceConfigRequestV2 request = new(_lines) { Guard = new DeviceConfigGuardV2("show interface", RequireMatches: "interface up") };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Applied);
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that an invalid guard pattern fails as unsupported before any push.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_GuardInvalidPattern_FailsUnsupported()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = TestHarness.Configs(client);
		DeviceConfigRequestV2 request = new(_lines) { Guard = new DeviceConfigGuardV2("show run", SkipIfMatches: "(") };

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Configs);
	}

	#endregion

	#region Rollback

	/// <summary>
	/// Verifies that rollback lines are sent after a rejection and the result reports it, without save (the rollback of a commit-model platform is covered by the commit
	/// safety tests: it never carries a commit either).
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectedWithRollback_SendsRollbackLines()
	{
		// Arrange
		string[] rollback = ["interface Gi0/1", "no description"];
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1
				? Task.FromResult(new ConfigResult { Output = "% Invalid", ErrorDetected = true, ErrorLine = "bogus" })
				: Accept("rolled back"),
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client);
		DeviceConfigRequestV2 request = new(_lines)
		{
			Options = DeviceConfigOptions.SaveAfter,
			RollbackCommands = rollback,
			ErrorPattern = "^%",
			ReadTimeout = TimeSpan.FromSeconds(20),
		};

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.True(result.RolledBack);
		Assert.Null(result.RollbackError);
		Assert.Equal(2, client.Configs.Count);
		Assert.Equal(rollback, client.Configs[1].Lines);
		ConfigOptions rollbackOptions = client.Configs[1].Options!;
		Assert.False(rollbackOptions.SaveAfter);
		Assert.False(rollbackOptions.CommitAfter);
		Assert.Equal("^%", rollbackOptions.ErrorPattern);
		Assert.Equal(TimeSpan.FromSeconds(20), rollbackOptions.ReadTimeout);
	}

	/// <summary>
	/// Verifies that a rejection Core raises also triggers the rollback, and that raising keeps the outcome in the message.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_CoreRejectionWithRollbackAndRaise_ThrowsMentioningRollback()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1 ? throw new DeviceConfigException("x") { Command = "bogus" } : Accept(),
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(
			new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.OnErrorRaiseException, RollbackCommands = ["no description"] }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConfigRejected] [NT:Rollback=RolledBack] The device rejected the configuration line 'bogus'. The rollback commands were applied.", failure.Message);
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Equal(2, client.Configs.Count);
	}

	/// <summary>
	/// Verifies that a failing rollback is reported next to the original failure and does not mask it.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RollbackFails_ReportsRollbackError()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1
				? Task.FromResult(new ConfigResult { Output = "% Invalid", ErrorDetected = true, ErrorLine = "bogus" })
				: throw new DeviceReadTimeoutException($"rollback timed out {TestHarness.PASSWORD}"),
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = ["no description"] }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RolledBack);
		Assert.Equal("rollback timed out ***", result.RollbackError);
	}

	/// <summary>
	/// Verifies that a rollback the device rejects is reported as not rolled back.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RollbackRejected_ReportsRollbackError()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Task.FromResult(new ConfigResult { Output = "% Invalid", ErrorDetected = true, ErrorLine = "line" }) };
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = ["no description"] }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.False(result.RolledBack);
		Assert.Equal("The device rejected the rollback line 'line'.", result.RollbackError);
	}

	/// <summary>
	/// Verifies that a failure while the push was in progress, such as a lost prompt, triggers the rollback and is raised with its own code.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ReadTimeoutMidPush_RollsBackAndRaisesTimeout()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1 ? throw new DeviceReadTimeoutException("no prompt") : Accept(),
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = ["no description"] }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Timeout] [NT:Rollback=RolledBack] no prompt The rollback commands were applied.", failure.Message);
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
		Assert.Equal(2, client.Configs.Count);
		Assert.Null(failure.InnerException);
	}

	/// <summary>
	/// Verifies that a failure to enter configuration mode is raised without a rollback, since nothing was applied and the
	/// inverse commands could remove configuration that was already there.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ModeFailure_DoesNotRollBack()
	{
		// Arrange: entering configuration mode fails before the first line is written, so the session reports no line sent.
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceModeException(MODE_PROBLEM) { Kind = DeviceModeKind.Config },
			LinesSentFor = static (_, _) => 0,
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = ["no description"] }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal($"[NT:ConfigRejected] {MODE_PROBLEM}", failure.Message);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a wrong enable secret (a failure to enter enable mode) is a non-retriable authentication failure, with no rollback.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_EnableFailure_IsANonRetriableAuthFailure()
	{
		// Arrange: enable mode is entered before configuration mode, so no line was written.
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceModeException(MODE_PROBLEM) { Kind = DeviceModeKind.Enable },
			LinesSentFor = static (_, _) => 0,
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = ["no description"] }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:AuthFailed]", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a failure to connect is raised without attempting a rollback, since nothing was applied: the failure comes before the first line is
	/// written, so it is not a push under way (no rollback, and no partial token).
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ConnectFailure_DoesNotRollBack()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceConnectionException("refused"),
			LinesSentFor = static (_, _) => 0,
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = ["no description"] }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConnectFailed] refused", failure.Message);
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Single(client.Configs);
		Assert.Empty(client.NotedFailures);
	}

	/// <summary>
	/// Verifies that no rollback runs when none is configured or when the push succeeded.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_NoRollbackNeeded_SendsOnlyThePush()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = ["no description"] }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.False(result.RolledBack);
		Assert.Single(client.Configs);
	}

	#endregion
}
