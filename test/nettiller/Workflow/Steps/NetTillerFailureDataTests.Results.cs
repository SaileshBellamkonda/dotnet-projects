// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerFailureDataTests
{
	#region The results

	/// <summary>
	/// Verifies that a probe that fails reports the category and the retry flag of the failure it saw: from the exception when the client raised it, from the type name when the
	/// client reported it in the probe result, and as the step's own timeout when the step gave up.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_ReportsTheFailureData()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient raising = new() { OnTestConnection = _ => throw new DeviceAuthenticationException("bad login") };
		FakeNetTillerClient reporting = new() { OnTestConnection = _ => Task.FromResult(new DeviceProbeResult { Connected = false, Host = "10.0.0.1", ErrorKind = nameof(DeviceConnectTimeoutException), Error = "no answer" }) };
		FakeNetTillerClient hung = new();
		hung.OnTestConnection = async _ =>
		{
			await Task.Delay(Timeout.Infinite, hung.LastProbeToken).ConfigureAwait(true);
			return new DeviceProbeResult { Connected = true, Host = "10.0.0.1" };
		};
		DeviceProbeRequestV2 request = new();

		// Act
		DeviceProbeResultV2 fromException = await TestHarness.Commands(raising).TestConnectionV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceProbeResultV2 fromResult = await TestHarness.Commands(reporting).TestConnectionV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Task<DeviceProbeResultV2> running = TestHarness.Commands(hung, timeProvider: time).TestConnectionV2Async(request, TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(5));
		DeviceProbeResultV2 timedOut = await running.ConfigureAwait(true);

		// Assert
		Assert.Equal((DeviceErrorCodes.AUTH_FAILED, DeviceFailureKind.AuthenticationFailed, false), (fromException.ErrorCode, fromException.FailureKind, fromException.IsRetriable));
		Assert.Equal((DeviceErrorCodes.TIMEOUT, DeviceFailureKind.ConnectTimeout, true), (fromResult.ErrorCode, fromResult.FailureKind, fromResult.IsRetriable));
		Assert.Equal((DeviceErrorCodes.TIMEOUT, DeviceFailureKind.StepTimeout, true), (timedOut.ErrorCode, timedOut.FailureKind, timedOut.IsRetriable));
	}

	/// <summary>
	/// Verifies the lockout guard in the mapper: the exception is an authentication failure by type, so its code is the authentication code and the retry class follows it, while the category of the
	/// result is the lockout guard's own and the device was not touched.
	/// </summary>
	[Fact]
	public void DataFor_ALockoutRefusal_ReportsTheLockoutGuardCategoryWithTheAuthenticationCode()
	{
		// Arrange
		DeviceAuthenticationException lockout = new("x") { FailureKind = NetTillerFailureKind.LockoutGuard };

		// Act
		string code = NetTillerFailureMapper.CodeFor(lockout);
		NetTillerFailureMapper.FailureData data = NetTillerFailureMapper.DataFor(lockout, code);

		// Assert
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, code);
		Assert.Equal(new NetTillerFailureMapper.FailureData(DeviceFailureKind.LockoutGuard, IsRetriable: false, DeviceStateImpact.None), data);
		Assert.True(NetTillerFailure.IsNonRetriableCode(code));
		Assert.Equal((int)NetTillerFailureKind.LockoutGuard, (int)data.Kind);
	}

	/// <summary>
	/// Verifies the decision about the probe: the probe's table has the name of the exception type and nothing else, so a lockout refusal (the authentication exception with a refined kind) is read as the plain
	/// authentication failure that its type is, and the lockout category reaches a result only where the exception itself is at hand.
	/// </summary>
	[Fact]
	public void KindForTypeName_ForTheTypeOfALockoutRefusal_IsTheAuthenticationFailure()
	{
		// Act
		DeviceFailureKind byName = NetTillerFailureMapper.KindForTypeName(typeof(DeviceAuthenticationException).Name);
		DeviceFailureKind qualified = NetTillerFailureMapper.KindForTypeName(typeof(DeviceAuthenticationException).FullName);

		// Assert
		Assert.Equal(DeviceFailureKind.AuthenticationFailed, byName);
		Assert.Equal(DeviceFailureKind.AuthenticationFailed, qualified);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, NetTillerFailureMapper.CodeForKind(typeof(DeviceAuthenticationException).Name));
	}

	/// <summary>
	/// Verifies a probe of a locked-out device: when the client raised the refusal, the result carries the lockout category; when the client only reported the type name in the probe result, it carries the
	/// authentication category. Both keep the authentication code and are not retriable.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_ForALockedOutDevice_ReportsTheLockoutOnlyWhereTheExceptionIsAtHand()
	{
		// Arrange
		FakeNetTillerClient raising = new() { OnTestConnection = _ => throw new DeviceAuthenticationException("locked out") { FailureKind = NetTillerFailureKind.LockoutGuard } };
		FakeNetTillerClient reporting = new() { OnTestConnection = _ => Task.FromResult(new DeviceProbeResult { Connected = false, Host = "10.0.0.1", ErrorKind = nameof(DeviceAuthenticationException), Error = "locked out" }) };
		DeviceProbeRequestV2 request = new();

		// Act
		DeviceProbeResultV2 fromException = await TestHarness.Commands(raising).TestConnectionV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceProbeResultV2 fromResult = await TestHarness.Commands(reporting).TestConnectionV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal((DeviceErrorCodes.AUTH_FAILED, DeviceFailureKind.LockoutGuard, false), (fromException.ErrorCode, fromException.FailureKind, fromException.IsRetriable));
		Assert.Equal((DeviceErrorCodes.AUTH_FAILED, DeviceFailureKind.AuthenticationFailed, false), (fromResult.ErrorCode, fromResult.FailureKind, fromResult.IsRetriable));
	}

	/// <summary>
	/// Verifies that a probe that succeeds reports no failure data.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_WhenConnected_ReportsNoFailureData()
	{
		// Act
		DeviceProbeResultV2 result = await TestHarness.Commands(new FakeNetTillerClient()).TestConnectionV2Async(new DeviceProbeRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Connected);
		Assert.Null(result.FailureKind);
		Assert.Null(result.IsRetriable);
	}

	/// <summary>
	/// Verifies that a type detection that cannot reach the device reports the failure data, and that one that works reports none.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_ReportsTheFailureData()
	{
		// Arrange
		FakeNetTillerClient busy = new() { OnDetectDeviceType = _ => throw new DeviceBusyException("all sessions in use") };

		// Act
		DeviceDetectResultV2 failed = await TestHarness.Commands(busy).DetectDeviceTypeV2Async(new DeviceDetectRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceDetectResultV2 detected = await TestHarness.Commands(new FakeNetTillerClient()).DetectDeviceTypeV2Async(new DeviceDetectRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal((DeviceErrorCodes.DEVICE_BUSY, DeviceFailureKind.DeviceBusy, true), (failed.ErrorCode, failed.FailureKind, failed.IsRetriable));
		Assert.Null(detected.FailureKind);
		Assert.Null(detected.IsRetriable);
	}

	/// <summary>
	/// Verifies that a command whose output matched the request's error pattern carries a retry flag from its code and no category: the finding is the step's, not a failure of
	/// the library.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ARejectedCommand_HasNoCategoryAndIsNotRetriable()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = "% Invalid input" }) };

		// Act
		DeviceCommandResultV2 rejected = await TestHarness.Commands(client).SendCommandV2Async(new DeviceCommandRequestV2("show bogus") { ErrorPattern = "Invalid" }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceCommandResultV2 fine = await TestHarness.Commands(client).SendCommandV2Async(new DeviceCommandRequestV2("show version"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, rejected.ErrorCode);
		Assert.Null(rejected.FailureKind);
		Assert.False(rejected.IsRetriable);
		Assert.Null(fine.IsRetriable);
	}

	/// <summary>
	/// Verifies that a configuration the device rejected is reported as a rejection that a repeat does not fix, and one that was accepted reports no failure data.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ARejection_IsConfigRejectedAndNotRetriable()
	{
		// Arrange
		FakeNetTillerClient rejecting = new() { OnSendConfig = (_, _, _) => Task.FromResult(new ConfigResult { Output = "% Invalid input", ErrorDetected = true, ErrorLine = "bogus" }), LinesSentFor = (_, _) => 1 };
		DeviceConfigRequestV2 request = new(["bogus"]);

		// Act
		DeviceConfigResultV2 rejected = await TestHarness.Configs(rejecting).SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceConfigResultV2 accepted = await TestHarness.Configs(new FakeNetTillerClient()).SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(DeviceFailureKind.ConfigRejected, rejected.FailureKind);
		Assert.False(rejected.IsRetriable);
		Assert.Null(accepted.FailureKind);
		Assert.Null(accepted.IsRetriable);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, accepted.Rollback);
	}

	/// <summary>
	/// Verifies that a save or a commit that fails after the device may have been touched says so in the reason, and one that failed before the device was reached does not.
	/// </summary>
	/// <param name="operation">The operation.</param>
	/// <param name="touched">Whether the failure may have changed the device.</param>
	[Theory]
	[InlineData("save", true)]
	[InlineData("save", false)]
	[InlineData("commit", true)]
	[InlineData("commit", false)]
	public async Task SaveAndCommit_WhenTheFailureMayHaveChangedTheDevice_SayTheOutcomeIsUnknown(string operation, bool touched)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(operation);
		NetTillerException exception = touched ? new DeviceReadTimeoutException("no prompt") : new DeviceAuthenticationException("bad login");
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw exception };
		NetTillerConfigSteps steps = TestHarness.Configs(client, coreOptions: TestHarness.CoreOptions(o => o.DeviceType = "juniper_junos"));

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => operation == "save"
			? steps.SaveConfigV2Async(new DeviceConfigSaveRequestV2(), TestContext.Current.CancellationToken)
			: steps.CommitConfigV2Async(new DeviceConfigCommitRequestV2(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(touched ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
	}

	#endregion
}
