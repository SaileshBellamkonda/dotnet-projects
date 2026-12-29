// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using TestKitTime = GoldBull.NetTiller.Testing.ManualTimeProvider;

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps;

/// <summary>
/// The four steps that change a device: one client call for a transaction, the mapping of the request, the failures that leave the state unknown, the confirmed commit and the dry run.
/// </summary>
public sealed class NetConfWriteStepTests
{
	internal const string CONFIG = """<a xmlns="urn:x"><b>1</b></a>""";

	internal const string PERSIST = "abcdefghijklmnopqrstuvwx";

	[Fact(Timeout = 30_000)]
	public async Task ApplyChangeAsync_SendsOneRequestThatHoldsEveryOption()
	{
		// Arrange
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromResult(new NetConfResult { Errors = [new NetConfRpcError { Severity = NetConfErrorSeverity.Warning, Tag = "operation-failed", Message = $"note {NetConfStepHost.PASSWORD}" }, new NetConfRpcError { Severity = NetConfErrorSeverity.Warning }] }) };
		await using ServiceProvider provider = NetConfStepHost.Build(client);
		NetConfApplyChangeStepRequestV1 request = new(CONFIG) { Target = NetConfStepDatastore.Running, DefaultOperation = NetConfStepDefaultOperation.Replace, Validate = true, SaveToStartup = true };

		// Act
		NetConfApplyChangeStepResultV1 result = await NetConfStepHost.Steps(provider).ApplyChangeAsync(request, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["apply-change"], client.Calls);
		NetConfEditRequest sent = Assert.Single(client.Edits);
		Assert.Equal((CONFIG, NetConfDatastore.Running, NetConfDefaultOperation.Replace, true, true, false), (sent.ConfigXml, sent.Target, sent.DefaultOperation, sent.Validate, sent.SaveToStartup, sent.DryRun));
		Assert.True(result is { Committed: true, Executed: true, AlreadyApplied: false, PlannedText: null });
		Assert.Equal([("operation-failed", "note ***"), (null, null)], result.Warnings.Select(static warning => (warning.Tag, warning.Message)));
	}

	[Fact(Timeout = 30_000)]
	public async Task EditSteps_PassTheDefaultOperationThrough()
	{
		// Arrange
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfStepHost.Build(client);

		// Act
		_ = await NetConfStepHost.Steps(provider).ApplyChangeAsync(new NetConfApplyChangeStepRequestV1(CONFIG) { DefaultOperation = NetConfStepDefaultOperation.None }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(NetConfDefaultOperation.None, Assert.Single(client.Edits).DefaultOperation);
	}

	[Fact(Timeout = 30_000)]
	public async Task ApplyChangeAsync_ForADryRun_ReturnsThePlanAndReadsNothing()
	{
		// Arrange
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromResult(new NetConfResult { PlannedText = "lock candidate" }) };
		await using ServiceProvider provider = NetConfStepHost.Build(client);
		NetConfApplyChangeStepRequestV1 request = new("""<a xmlns="urn:x" xmlns:nc="urn:ietf:params:xml:ns:netconf:base:1.0" nc:operation="create"/>""") { DryRun = true, IdempotencyKey = "k" };

		// Act
		NetConfApplyChangeStepResultV1 result = await NetConfStepHost.Steps(provider).ApplyChangeAsync(request, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["apply-change"], client.Calls);
		Assert.True(Assert.Single(client.Edits).DryRun);
		Assert.True(result is { Committed: false, Executed: false, PlannedText: "lock candidate" });
	}

	[Fact(Timeout = 30_000)]
	public async Task ApplyConfirmedAsync_SendsTheTimeoutAndReturnsThePersistId()
	{
		// Arrange
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromResult(new NetConfResult { PersistId = PERSIST }) };
		await using ServiceProvider provider = NetConfStepHost.Build(client);
		INetConfSteps steps = NetConfStepHost.Steps(provider);

		// Act
		NetConfApplyConfirmedStepResultV1 first = await steps.ApplyConfirmedAsync(new NetConfApplyConfirmedStepRequestV1(CONFIG), cancellationToken: TestContext.Current.CancellationToken);
		_ = await steps.ApplyConfirmedAsync(new NetConfApplyConfirmedStepRequestV1(CONFIG) { ConfirmTimeoutSeconds = 45, Validate = true }, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(first is { Committed: true, Executed: true, PersistId: PERSIST });
		Assert.Equal([TimeSpan.FromSeconds(120), TimeSpan.FromSeconds(45)], client.ConfirmTimeouts);
		Assert.All(client.Edits, static edit => Assert.Null(edit.PersistToken));
		Assert.True(client.Edits[1].Validate);
	}

	[Fact(Timeout = 30_000)]
	public async Task ConfirmCommitAndDiscardChanges_CallTheClient()
	{
		// Arrange
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfStepHost.Build(client);
		INetConfSteps steps = NetConfStepHost.Steps(provider);

		// Act
		NetConfConfirmCommitStepResultV1 confirmed = await steps.ConfirmCommitAsync(new NetConfConfirmCommitStepRequestV1(PERSIST), TestContext.Current.CancellationToken);
		NetConfDiscardChangesStepResultV1 discarded = await steps.DiscardChangesAsync(new NetConfDiscardChangesStepRequestV1(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["confirm-commit", "discard-changes"], client.Calls);
		Assert.Equal([PERSIST], client.PersistIds);
		Assert.True(confirmed is { Committed: true, Executed: true, AlreadyConfirmed: false });
		Assert.True(discarded.Executed);
	}

	[Fact(Timeout = 30_000)]
	public async Task CancelCommitAsync_SendsThePersistId()
	{
		// Arrange
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromResult(new NetConfResult { Errors = [new() { Tag = "partial", Severity = NetConfErrorSeverity.Warning }] }) };
		await using ServiceProvider provider = NetConfStepHost.Build(client);

		// Act
		NetConfCancelCommitStepResultV1 result = await NetConfStepHost.Steps(provider).CancelCommitAsync(new NetConfCancelCommitStepRequestV1(PERSIST), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["cancel-commit"], client.Calls);
		Assert.Equal([PERSIST], client.PersistIds);
		Assert.True(result is { Executed: true, AlreadyCancelled: false });
		Assert.Equal("partial", Assert.Single(result.Warnings).Tag);
	}

	private static Func<INetConfSteps, CancellationToken, Task> Verb(string verb) => verb switch
	{
		"apply-change" => static (steps, token) => steps.ApplyChangeAsync(new NetConfApplyChangeStepRequestV1(CONFIG), token),
		"apply-confirmed" => static (steps, token) => steps.ApplyConfirmedAsync(new NetConfApplyConfirmedStepRequestV1(CONFIG), cancellationToken: token),
		"confirm-commit" => static (steps, token) => steps.ConfirmCommitAsync(new NetConfConfirmCommitStepRequestV1(PERSIST), token),
		"cancel-commit" => static (steps, token) => steps.CancelCommitAsync(new NetConfCancelCommitStepRequestV1(PERSIST), token),
		_ => static (steps, token) => steps.DiscardChangesAsync(new NetConfDiscardChangesStepRequestV1(), token),
	};

	[Theory(Timeout = 30_000)]
	[InlineData("apply-change")]
	[InlineData("apply-confirmed")]
	[InlineData("confirm-commit")]
	[InlineData("cancel-commit")]
	[InlineData("discard-changes")]
	public async Task WriteSteps_AfterTheFirstWrite_CarryTheUnknownRollbackToken(string verb)
	{
		// Arrange: the client reports a failure after a write was sent, as the runner of the package does.
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromException<NetConfResult>(new DeviceProtocolException("x") { DeviceStateImpact = DeviceStateImpact.Unknown }) };
		await using ServiceProvider provider = NetConfStepHost.Build(client);

		// Act
		(StepFailureException failure, string code) = await NetConfStepHost.FailureOfAsync(() => Verb(verb)(NetConfStepHost.Steps(provider), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.PROTOCOL_ERROR, code);
		Assert.Contains("[NT:Rollback=Unknown]", failure.Message, StringComparison.Ordinal);
	}

	[Theory(Timeout = 30_000)]
	[InlineData("apply-change")]
	[InlineData("apply-confirmed")]
	[InlineData("confirm-commit")]
	[InlineData("discard-changes")]
	public async Task WriteSteps_ForALockThatAnotherSessionHolds_AreDeviceBusyWithNoRollback(string verb)
	{
		// Arrange
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromException<NetConfResult>(new DeviceBusyException("x") { IsRetriable = true, DeviceStateImpact = DeviceStateImpact.None }) };
		await using ServiceProvider provider = NetConfStepHost.Build(client);

		// Act
		(StepFailureException failure, string code) = await NetConfStepHost.FailureOfAsync(() => Verb(verb)(NetConfStepHost.Steps(provider), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.DEVICE_BUSY, code);
		Assert.DoesNotContain("Rollback=Unknown", failure.Message, StringComparison.Ordinal);
	}

	[Theory(Timeout = 30_000)]
	[InlineData("apply-confirmed", DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	[InlineData("apply-change", DeviceErrorCodes.TIMEOUT)]
	public async Task WriteSteps_PastTheStepTimeout_SayWhetherACommitWasRequested(string verb, string expected)
	{
		// Arrange
		TestKitTime time = new();
		NetConfFakeClient client = new()
		{
			Answer = async (_, token) =>
			{
				await Task.Delay(Timeout.Infinite, token);
				return new NetConfResult();
			},
		};
		await using ServiceProvider provider = NetConfStepHost.Build(client, time: time);

		// Act
		Task running = Verb(verb)(NetConfStepHost.Steps(provider), TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromHours(1));
		(_, string code) = await NetConfStepHost.FailureOfAsync(() => running.WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(expected, code);
	}

	[Theory(Timeout = 30_000)]
	[InlineData("")]
	[InlineData("<a")]
	[InlineData("</w><w>")]
	[InlineData("<!DOCTYPE a><a xmlns=\"urn:x\"/>")]
	[InlineData("text only")]
	[InlineData(null)]
	public async Task EditSteps_WithAConfigurationThatIsNotElements_AreRefusedBeforeTheDevice(string? config)
	{
		// Arrange
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfStepHost.Build(client);
		INetConfSteps steps = NetConfStepHost.Steps(provider);

		// Act
		(_, string change) = await NetConfStepHost.FailureOfAsync(() => steps.ApplyChangeAsync(new NetConfApplyChangeStepRequestV1(config!), TestContext.Current.CancellationToken));
		(_, string confirmed) = await NetConfStepHost.FailureOfAsync(() => steps.ApplyConfirmedAsync(new NetConfApplyConfirmedStepRequestV1(config!), cancellationToken: TestContext.Current.CancellationToken));
		string confirm = DeviceErrorCodes.UNSUPPORTED;
		if (config is not null)
		{
			(_, confirm) = await NetConfStepHost.FailureOfAsync(() => steps.ConfirmCommitAsync(new NetConfConfirmCommitStepRequestV1(PERSIST) { ExpectedConfigXml = config }, TestContext.Current.CancellationToken));
		}

		// Assert
		Assert.Equal([DeviceErrorCodes.UNSUPPORTED, DeviceErrorCodes.UNSUPPORTED, DeviceErrorCodes.UNSUPPORTED], [change, confirmed, confirm]);
		Assert.Empty(client.Calls);
	}

	public static TheoryData<string> Refused { get; } = ["datastore", "operation", "confirm-timeout", "too-long", "persist-null", "persist-short", "persist-characters", "cancel-null", "cancel-short", "cancel-config"];

	[Theory(Timeout = 30_000)]
	[MemberData(nameof(Refused))]
	public async Task WriteSteps_WithAValueThatTheStepDoesNotTake_AreRefusedBeforeTheDevice(string problem)
	{
		// Arrange
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfStepHost.Build(client);
		INetConfSteps steps = NetConfStepHost.Steps(provider);
		CancellationToken token = TestContext.Current.CancellationToken;
		Func<Task> action = problem switch
		{
			"datastore" => () => steps.ApplyChangeAsync(new NetConfApplyChangeStepRequestV1(CONFIG) { Target = NetConfStepDatastore.Startup }, token),
			"operation" => () => steps.ApplyChangeAsync(new NetConfApplyChangeStepRequestV1(CONFIG) { DefaultOperation = (NetConfStepDefaultOperation)9 }, token),
			"confirm-timeout" => () => steps.ApplyConfirmedAsync(new NetConfApplyConfirmedStepRequestV1(CONFIG) { ConfirmTimeoutSeconds = 0 }, cancellationToken: token),
			"too-long" => () => steps.ApplyChangeAsync(new NetConfApplyChangeStepRequestV1($"<a xmlns=\"urn:x\">{new string('x', NetConfStepConstants.MAX_CONFIG_LENGTH)}</a>"), token),
			"persist-null" => () => steps.ConfirmCommitAsync(new NetConfConfirmCommitStepRequestV1(null!), token),
			"cancel-null" => () => steps.CancelCommitAsync(new NetConfCancelCommitStepRequestV1(null!), token),
			"cancel-short" => () => steps.CancelCommitAsync(new NetConfCancelCommitStepRequestV1("short"), token),
			"cancel-config" => () => steps.CancelCommitAsync(new NetConfCancelCommitStepRequestV1(PERSIST) { CancelledConfigXml = "<a" }, token),
			"persist-short" => () => steps.ConfirmCommitAsync(new NetConfConfirmCommitStepRequestV1("short"), token),
			_ => () => steps.ConfirmCommitAsync(new NetConfConfirmCommitStepRequestV1("abcdefghijklmno pqr"), token),
		};

		// Act
		(StepFailureException failure, string code) = await NetConfStepHost.FailureOfAsync(action);

		// Assert
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, code);
		Assert.DoesNotContain("Rollback", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Calls);
	}

	[Fact(Timeout = 30_000)]
	public async Task ApplyConfirmedAsync_WhenTheClientRefusesTheTimeout_IsUnsupported()
	{
		// Arrange
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromException<NetConfResult>(new ArgumentOutOfRangeException("confirmTimeout")) };
		await using ServiceProvider provider = NetConfStepHost.Build(client);

		// Act
		(_, string code) = await NetConfStepHost.FailureOfAsync(() => NetConfStepHost.Steps(provider).ApplyConfirmedAsync(new NetConfApplyConfirmedStepRequestV1(CONFIG), cancellationToken: TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, code);
	}

	[Fact(Timeout = 30_000)]
	public async Task WriteSteps_NeverPutThePersistIdInAFailureMessage()
	{
		// Arrange
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromException<NetConfResult>(new DeviceConfigException("refused")) };
		await using ServiceProvider provider = NetConfStepHost.Build(client);

		// Act
		(StepFailureException failure, _) = await NetConfStepHost.FailureOfAsync(() => NetConfStepHost.Steps(provider).ConfirmCommitAsync(new NetConfConfirmCommitStepRequestV1(PERSIST), TestContext.Current.CancellationToken));

		// Assert
		Assert.DoesNotContain(PERSIST, failure.ToString(), StringComparison.Ordinal);
	}
}
