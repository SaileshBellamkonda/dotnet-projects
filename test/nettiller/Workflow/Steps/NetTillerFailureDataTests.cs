// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests that a failure is typed as data: the contract's category and retry flag follow the failure data of the NetTiller exceptions (never message text), the mapper holds the one table that
/// connects the library's categories to the contract's, and the results carry the data.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerFailureDataTests
{
	/// <summary>
	/// Gets one instance of every exception type of the library, with the variants that the failure table tells apart.
	/// </summary>
	public static TheoryData<NetTillerException> LibraryExceptions =>
	[
		new DeviceAuthenticationException("x"),
		new DeviceHostKeyException("x"),
		new DeviceConnectTimeoutException("x"),
		new DeviceConnectionException("x"),
		new DeviceReadTimeoutException("x"),
		new DeviceReadException("x"),
		new DeviceOutputLimitExceededException("x") { Limit = 100 },
		new DevicePromptNotFoundException("x"),
		new DeviceCommitOutcomeUnknownException("x"),
		new DeviceCommitOutcomeUnknownException("x") { CommitConfirmed = true },
		new DeviceModeException("x") { Kind = DeviceModeKind.Enable },
		new DeviceModeException("x") { Kind = DeviceModeKind.Config },
		new DeviceConfigException("x"),
		new DeviceConfigException("x") { RetainedLineCount = 0 },
		new DeviceConfigException("x") { RetainedLineCount = 2 },
		new DeviceBusyException("x"),
		new DeviceUnsupportedException("x"),
		new DeviceFileTransferException("x"),
		new DeviceLeaseStoreException("x"),
		new DeviceAuthenticationException("x") { FailureKind = NetTillerFailureKind.LockoutGuard },
	];

	#region The table

	/// <summary>
	/// Verifies that every category of the library has a member of the same name and value in the contract, and that none falls to the default arm: a category that the library
	/// adds fails here until the mapper maps it.
	/// </summary>
	[Fact]
	public void KindOf_MapsEveryLibraryCategoryToTheMemberOfTheSameNameAndValue()
	{
		foreach (NetTillerFailureKind kind in Enum.GetValues<NetTillerFailureKind>())
		{
			// Act
			DeviceFailureKind mapped = NetTillerFailureMapper.KindOf(kind);

			// Assert
			Assert.True(kind.ToString() == mapped.ToString(), $"{kind} mapped to {mapped}.");
			Assert.Equal((int)kind, (int)mapped);
		}
	}

	/// <summary>
	/// Verifies the other direction: the contract has no category that the library does not have, except the one the step adds itself (its own time limit).
	/// </summary>
	[Fact]
	public void DeviceFailureKind_HasNothingBeyondTheLibraryCategoriesButTheStepTimeout()
	{
		// Act
		string[] extra = [.. Enum.GetNames<DeviceFailureKind>().Except(Enum.GetNames<NetTillerFailureKind>(), StringComparer.Ordinal)];

		// Assert
		Assert.Equal([nameof(DeviceFailureKind.StepTimeout)], extra);
		Assert.All(Enum.GetValues<NetTillerFailureKind>(), static kind => Assert.True((int)kind < (int)DeviceFailureKind.StepTimeout));
	}

	/// <summary>
	/// Verifies that the data of a result is the data of the exception: the library's kind, retry flag and impact, whatever the message says.
	/// </summary>
	/// <param name="exception">The exception.</param>
	[Theory]
	[MemberData(nameof(LibraryExceptions))]
	public void DataFor_ALibraryException_CarriesTheDataOfTheException(NetTillerException exception)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(exception);
		string code = NetTillerFailureMapper.CodeFor(exception);

		// Act
		NetTillerFailureMapper.FailureData data = NetTillerFailureMapper.DataFor(exception, code);

		// Assert
		Assert.Equal(NetTillerFailureMapper.KindOf(exception.FailureKind), data.Kind);
		Assert.Equal(exception.IsRetriable, data.IsRetriable);
		Assert.Equal(exception.DeviceStateImpact, data.Impact);
		Assert.NotEqual(DeviceFailureKind.Unknown, data.Kind);
	}

	/// <summary>
	/// Verifies that the retry flag of a result and the retry class of its code are one fact: for every library exception, the code is non-retriable exactly when the
	/// library says the exception is not retriable.
	/// </summary>
	/// <param name="exception">The exception.</param>
	[Theory]
	[MemberData(nameof(LibraryExceptions))]
	public void CodeFor_ALibraryException_AgreesWithTheRetryFlagOfTheLibrary(NetTillerException exception)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(exception);

		// Act
		string code = NetTillerFailureMapper.CodeFor(exception);

		// Assert
		Assert.Equal(exception.IsRetriable, !NetTillerFailure.IsNonRetriableCode(code));
	}

	/// <summary>
	/// Verifies the one deliberate difference between the library and the code: an exception of the library's base type is not retriable for the library, but its code is
	/// <c>Unknown</c>, which the retry policy treats as retriable because nothing says that a retry cannot help.
	/// </summary>
	[Fact]
	public void DataFor_ABareLibraryException_IsNotRetriableWhileItsCodeIs()
	{
		// Arrange
		NetTillerException bare = new("x");
		string code = NetTillerFailureMapper.CodeFor(bare);

		// Act
		NetTillerFailureMapper.FailureData data = NetTillerFailureMapper.DataFor(bare, code);

		// Assert
		Assert.Equal(DeviceErrorCodes.UNKNOWN, code);
		Assert.Equal(DeviceFailureKind.Unknown, data.Kind);
		Assert.False(data.IsRetriable);
		Assert.False(NetTillerFailure.IsNonRetriableCode(code));
	}

	/// <summary>
	/// Verifies that the data is read from the instance: a plugin that refines the failure data at its throw site (the properties can be set with <see langword="init"/>) is
	/// reported as it said, not as the type would be.
	/// </summary>
	[Fact]
	public void DataFor_ARefinedLibraryException_ReportsTheRefinement()
	{
		// Arrange
		DeviceConfigException refined = new("x") { FailureKind = NetTillerFailureKind.DeviceBusy, IsRetriable = true, DeviceStateImpact = DeviceStateImpact.None };

		// Act
		NetTillerFailureMapper.FailureData data = NetTillerFailureMapper.DataFor(refined, DeviceErrorCodes.CONFIG_REJECTED);

		// Assert
		Assert.Equal(new NetTillerFailureMapper.FailureData(DeviceFailureKind.DeviceBusy, IsRetriable: true, DeviceStateImpact.None), data);
	}

	/// <summary>
	/// Verifies the data of a failure that did not come from the library: the request the step itself refused is an unsupported request that touched nothing, and any other
	/// exception is unclassified, with the retry class of its code and an unknown impact.
	/// </summary>
	[Fact]
	public void DataFor_AnExceptionOfTheRuntime_IsUnclassifiedWithTheRetryClassOfItsCode()
	{
		// Act
		NetTillerFailureMapper.FailureData request = NetTillerFailureMapper.DataFor(new NetTillerRequestException("bad"), DeviceErrorCodes.UNSUPPORTED);
		NetTillerFailureMapper.FailureData timeout = NetTillerFailureMapper.DataFor(new TimeoutException("slow"), DeviceErrorCodes.TIMEOUT);
		NetTillerFailureMapper.FailureData defect = NetTillerFailureMapper.DataFor(new InvalidOperationException("odd"), DeviceErrorCodes.UNKNOWN);

		// Assert
		Assert.Equal(new NetTillerFailureMapper.FailureData(DeviceFailureKind.Unsupported, IsRetriable: false, DeviceStateImpact.None), request);
		Assert.Equal(new NetTillerFailureMapper.FailureData(DeviceFailureKind.Unknown, IsRetriable: true, DeviceStateImpact.Unknown), timeout);
		Assert.Equal(new NetTillerFailureMapper.FailureData(DeviceFailureKind.Unknown, IsRetriable: true, DeviceStateImpact.Unknown), defect);
	}

	/// <summary>
	/// Verifies the probe's table, which only has the name of the exception type: it gives the category of the library for each type a probe can report, a fallback of
	/// <c>ConnectFailed</c> for no name at all, and <c>Unknown</c> for a name it does not know; a name with a namespace is read by its last part.
	/// </summary>
	/// <param name="exception">The exception whose type name Core reports.</param>
	[Theory]
	[MemberData(nameof(LibraryExceptions))]
	public void KindForTypeName_ForTheTypesAProbeReports_IsTheKindOfTheLibraryException(NetTillerException exception)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(exception);

		// Act
		DeviceFailureKind byName = NetTillerFailureMapper.KindForTypeName(exception.GetType().Name);
		DeviceFailureKind qualified = NetTillerFailureMapper.KindForTypeName(exception.GetType().FullName);

		// Assert
		Assert.Equal(byName, qualified);
		if (exception is DeviceConfigException or DeviceFileTransferException or DeviceModeException { Kind: not DeviceModeKind.Enable })
		{
			// A probe never configures or transfers, and a mode failure in a probe is the enable step of the session preparation (an authentication failure).
			Assert.Equal(exception is DeviceModeException ? DeviceFailureKind.AuthenticationFailed : DeviceFailureKind.Unknown, byName);
		}
		else if (exception.FailureKind == NetTillerFailureKind.LockoutGuard)
		{
			// The probe result carries the type name and nothing else, so the lockout refinement (a kind set on an instance of the authentication exception) is not visible to it: a probe of a locked-out device reports the type's category.
			Assert.Equal(DeviceFailureKind.AuthenticationFailed, byName);
		}
		else
		{
			Assert.Equal(NetTillerFailureMapper.KindOf(exception.FailureKind), byName);
		}
	}

	/// <summary>
	/// Verifies the fallbacks of the probe's table.
	/// </summary>
	[Fact]
	public void KindForTypeName_WithoutAKnownName_FallsBack()
	{
		Assert.Equal(DeviceFailureKind.ConnectFailed, NetTillerFailureMapper.KindForTypeName(null));
		Assert.Equal(DeviceFailureKind.ConnectFailed, NetTillerFailureMapper.KindForTypeName("  "));
		Assert.Equal(DeviceFailureKind.Unknown, NetTillerFailureMapper.KindForTypeName("SomethingElse"));
	}

	#endregion

	#region The executor

	/// <summary>
	/// Verifies that the executor describes a failure with the data of its exception, scrubbed and bounded like the message, and that an operation's own classifier changes
	/// the code and nothing else.
	/// </summary>
	[Fact]
	public void Describe_CarriesTheDataOfTheException_AndAClassifierChangesOnlyTheCode()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		DeviceBusyException busy = new("all sessions in use");

		// Act
		NetTillerFailureInfo plain = executor.Describe(busy);
		NetTillerFailureInfo classified = executor.Describe(busy, static _ => DeviceErrorCodes.UNSUPPORTED);

		// Assert
		Assert.Equal(new NetTillerFailureInfo(DeviceErrorCodes.DEVICE_BUSY, "all sessions in use", DeviceFailureKind.DeviceBusy, IsRetriable: true, DeviceStateImpact.None), plain);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, classified.Code);
		Assert.Equal(plain.Kind, classified.Kind);
		Assert.Equal(plain.IsRetriable, classified.IsRetriable);
	}

	/// <summary>
	/// Verifies the rule for what a failure that is raised from the executor says about the device: an operation that can change the device is reported as unknown unless the
	/// library says the failure left it alone, and one that cannot is never reported as changed.
	/// </summary>
	/// <param name="operation">The operation.</param>
	/// <param name="impact">The impact the library reports.</param>
	/// <param name="expected">The expected outcome.</param>
	[Theory]
	[InlineData(NetTillerOperations.CONFIG_SAVE, DeviceStateImpact.None, NetTillerRollbackOutcome.NotNeeded)]
	[InlineData(NetTillerOperations.CONFIG_SAVE, DeviceStateImpact.Unknown, NetTillerRollbackOutcome.Unknown)]
	[InlineData(NetTillerOperations.CONFIG_COMMIT, DeviceStateImpact.Changed, NetTillerRollbackOutcome.Unknown)]
	[InlineData(NetTillerOperations.COMMAND_SEND, DeviceStateImpact.Unknown, NetTillerRollbackOutcome.NotNeeded)]
	[InlineData(NetTillerOperations.FILE_UPLOAD, DeviceStateImpact.Changed, NetTillerRollbackOutcome.NotNeeded)]
	public void DefaultRollbackFor_FollowsTheImpactOnlyForAnOperationThatChangesTheDevice(string operation, DeviceStateImpact impact, NetTillerRollbackOutcome expected)
	{
		// Arrange
		NetTillerFailureInfo info = new(DeviceErrorCodes.TIMEOUT, "x", DeviceFailureKind.ReadTimeout, IsRetriable: true, impact);

		// Act
		NetTillerRollbackOutcome outcome = NetTillerStepExecutor.DefaultRollbackFor(operation).Invoke(info);

		// Assert
		Assert.Equal(expected, outcome);
	}

	/// <summary>
	/// Verifies that a failure the step raises with accepted lines still on the device is never reported as one that left it untouched, even when the caller says so.
	/// </summary>
	[Fact]
	public void CreateLoggedFailure_WithPartiallyAppliedLines_IsNeverNotNeeded()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		StepFailureException failure = executor.CreateLoggedFailure("config.send", "cisco_ios", new DeviceTarget("sw01"), DeviceErrorCodes.TIMEOUT, "x", partiallyApplied: true);

		// Assert
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
	}

	#endregion

	#region The catalog

	/// <summary>
	/// Verifies that the catalog lists every operation once, with the name and version of the step it runs, and only the three that can change the device as such.
	/// </summary>
	[Fact]
	public void Catalog_ListsTheElevenOperationsWithTheirSteps()
	{
		// Arrange
		(string Name, string Version)[] expected =
		[
			(NetTillerWorkflowConstants.STEP_COMMAND_SEND_NAME, NetTillerWorkflowConstants.STEP_COMMAND_SEND_VERSION),
			(NetTillerWorkflowConstants.STEP_COMMAND_SEND_BATCH_NAME, NetTillerWorkflowConstants.STEP_COMMAND_SEND_BATCH_VERSION),
			(NetTillerWorkflowConstants.STEP_CONNECTION_TEST_NAME, NetTillerWorkflowConstants.STEP_CONNECTION_TEST_VERSION),
			(NetTillerWorkflowConstants.STEP_DEVICE_DETECT_NAME, NetTillerWorkflowConstants.STEP_DEVICE_DETECT_VERSION),
			(NetTillerWorkflowConstants.STEP_PORT_PROFILE_NAME, NetTillerWorkflowConstants.STEP_PORT_PROFILE_VERSION),
			(NetTillerWorkflowConstants.STEP_CONFIG_SEND_NAME, NetTillerWorkflowConstants.STEP_CONFIG_SEND_VERSION),
			(NetTillerWorkflowConstants.STEP_CONFIG_GET_NAME, NetTillerWorkflowConstants.STEP_CONFIG_GET_VERSION),
			(NetTillerWorkflowConstants.STEP_CONFIG_SAVE_NAME, NetTillerWorkflowConstants.STEP_CONFIG_SAVE_VERSION),
			(NetTillerWorkflowConstants.STEP_CONFIG_COMMIT_NAME, NetTillerWorkflowConstants.STEP_CONFIG_COMMIT_VERSION),
			(NetTillerWorkflowConstants.STEP_FILE_UPLOAD_NAME, NetTillerWorkflowConstants.STEP_FILE_UPLOAD_VERSION),
			(NetTillerWorkflowConstants.STEP_FILE_DOWNLOAD_NAME, NetTillerWorkflowConstants.STEP_FILE_DOWNLOAD_VERSION),
		];

		// Act
		IReadOnlyList<NetTillerOperations.OperationInfo> catalog = NetTillerOperations.Catalog;

		// Assert
		Assert.Equal(expected, catalog.Select(static info => (info.StepName, info.StepVersion)));
		Assert.Equal(catalog.Count, catalog.Select(static info => info.Operation).Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(
			[NetTillerOperations.CONFIG_SEND, NetTillerOperations.CONFIG_SAVE, NetTillerOperations.CONFIG_COMMIT],
			catalog.Where(static info => info.ChangesDevice).Select(static info => info.Operation));
		Assert.Equal(NetTillerOperations.CONFIG_SAVE, NetTillerOperations.Find("config.save")?.Operation);
		Assert.Null(NetTillerOperations.Find("config.unknown"));
	}

	#endregion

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
