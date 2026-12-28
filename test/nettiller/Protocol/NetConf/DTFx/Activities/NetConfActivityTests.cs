// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using TestKitTime = GoldBull.NetTiller.Testing.ManualTimeProvider;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// The activities that change a device: one client call for a transaction, the mapping of the request, the failures that leave the state unknown, the confirmed commit and the dry run.
/// </summary>
public sealed class NetConfActivityTests
{
	internal const string CONFIG = """<a xmlns="urn:x"><b>1</b></a>""";

	internal const string PERSIST = "abcdefghijklmnopqrstuvwx";

	[Fact(Timeout = 30_000)]
	public async Task ApplyChangeAsync_SendsOneRequestThatHoldsEveryOption()
	{
		// Arrange
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromResult(new NetConfResult { Errors = [new NetConfRpcError { Severity = NetConfErrorSeverity.Warning, Tag = "operation-failed", Message = $"note {NetConfActivityHost.PASSWORD}" }, new NetConfRpcError { Severity = NetConfErrorSeverity.Warning }] }) };
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		NetConfApplyChangeActivityRequestV1 request = new(CONFIG) { Target = NetConfActivityDatastore.Running, DefaultOperation = NetConfActivityDefaultOperation.Replace, Validate = true, SaveToStartup = true };

		// Act
		NetConfApplyChangeActivityResultV1 result = await NetConfActivityHost.Activities(provider).ApplyChangeAsync(request).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["apply-change"], client.Calls);
		NetConfEditRequest sent = Assert.Single(client.Edits);
		Assert.Equal((CONFIG, NetConfDatastore.Running, NetConfDefaultOperation.Replace, true, true, false), (sent.ConfigXml, sent.Target, sent.DefaultOperation, sent.Validate, sent.SaveToStartup, sent.DryRun));
		Assert.True(result is { Committed: true, Executed: true, AlreadyApplied: false, PlannedText: null });
		Assert.Equal([("operation-failed", "note ***"), (null, null)], result.Warnings.Select(static warning => (warning.Tag, warning.Message)));
	}

	[Fact(Timeout = 30_000)]
	public async Task EditActivities_PassTheDefaultOperationThrough()
	{
		// Arrange
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfActivityHost.Build(client);

		// Act
		_ = await NetConfActivityHost.Activities(provider).ApplyChangeAsync(new NetConfApplyChangeActivityRequestV1(CONFIG) { DefaultOperation = NetConfActivityDefaultOperation.None }).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(NetConfDefaultOperation.None, Assert.Single(client.Edits).DefaultOperation);
	}

	[Fact(Timeout = 30_000)]
	public async Task ApplyChangeAsync_ForADryRun_ReturnsThePlanAndReadsNothing()
	{
		// Arrange
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromResult(new NetConfResult { PlannedText = "lock candidate" }) };
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		NetConfApplyChangeActivityRequestV1 request = new("""<a xmlns="urn:x" xmlns:nc="urn:ietf:params:xml:ns:netconf:base:1.0" nc:operation="create"/>""") { DryRun = true, IdempotencyKey = "k" };

		// Act
		NetConfApplyChangeActivityResultV1 result = await NetConfActivityHost.Activities(provider).ApplyChangeAsync(request).WaitAsync(TestContext.Current.CancellationToken);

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
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		INetConfActivities activities = NetConfActivityHost.Activities(provider);

		// Act
		NetConfApplyConfirmedActivityResultV1 first = await activities.ApplyConfirmedAsync(new NetConfApplyConfirmedActivityRequestV1(CONFIG)).WaitAsync(TestContext.Current.CancellationToken);
		_ = await activities.ApplyConfirmedAsync(new NetConfApplyConfirmedActivityRequestV1(CONFIG) { ConfirmTimeoutSeconds = 45, Validate = true }).WaitAsync(TestContext.Current.CancellationToken);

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
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		INetConfActivities activities = NetConfActivityHost.Activities(provider);

		// Act
		NetConfConfirmCommitActivityResultV1 confirmed = await activities.ConfirmCommitAsync(new NetConfConfirmCommitActivityRequestV1(PERSIST)).WaitAsync(TestContext.Current.CancellationToken);
		NetConfDiscardChangesActivityResultV1 discarded = await activities.DiscardChangesAsync(new NetConfDiscardChangesActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken);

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
		await using ServiceProvider provider = NetConfActivityHost.Build(client);

		// Act
		NetConfCancelCommitActivityResultV1 result = await NetConfActivityHost.Activities(provider).CancelCommitAsync(new NetConfCancelCommitActivityRequestV1(PERSIST)).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["cancel-commit"], client.Calls);
		Assert.Equal([PERSIST], client.PersistIds);
		Assert.True(result is { Executed: true, AlreadyCancelled: false });
		Assert.Equal("partial", Assert.Single(result.Warnings).Tag);
	}

	private static Func<INetConfActivities, Task> Verb(string verb) => verb switch
	{
		"apply-change" => static activities => activities.ApplyChangeAsync(new NetConfApplyChangeActivityRequestV1(CONFIG)).WaitAsync(TestContext.Current.CancellationToken),
		"apply-confirmed" => static activities => activities.ApplyConfirmedAsync(new NetConfApplyConfirmedActivityRequestV1(CONFIG)).WaitAsync(TestContext.Current.CancellationToken),
		"confirm-commit" => static activities => activities.ConfirmCommitAsync(new NetConfConfirmCommitActivityRequestV1(PERSIST)).WaitAsync(TestContext.Current.CancellationToken),
		"cancel-commit" => static activities => activities.CancelCommitAsync(new NetConfCancelCommitActivityRequestV1(PERSIST)).WaitAsync(TestContext.Current.CancellationToken),
		_ => static activities => activities.DiscardChangesAsync(new NetConfDiscardChangesActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken),
	};

	[Theory(Timeout = 30_000)]
	[InlineData("apply-change")]
	[InlineData("apply-confirmed")]
	[InlineData("confirm-commit")]
	[InlineData("cancel-commit")]
	[InlineData("discard-changes")]
	public async Task WriteActivities_AfterTheFirstWrite_CarryTheUnknownRollbackToken(string verb)
	{
		// Arrange: the client reports a failure after a write was sent, as the runner of the package does.
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromException<NetConfResult>(new DeviceProtocolException("x") { DeviceStateImpact = DeviceStateImpact.Unknown }) };
		await using ServiceProvider provider = NetConfActivityHost.Build(client);

		// Act
		(DurableTaskFailureException failure, string code) = await NetConfActivityHost.FailureOfAsync(() => Verb(verb)(NetConfActivityHost.Activities(provider)).WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.PROTOCOL_ERROR, code);
		Assert.Contains("[NT:Rollback=Unknown]", failure.Message, StringComparison.Ordinal);
	}

	[Theory(Timeout = 30_000)]
	[InlineData("apply-change")]
	[InlineData("apply-confirmed")]
	[InlineData("confirm-commit")]
	[InlineData("cancel-commit")]
	[InlineData("discard-changes")]
	public async Task WriteActivities_ForALockThatAnotherSessionHolds_AreDeviceBusyWithNoRollback(string verb)
	{
		// Arrange
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromException<NetConfResult>(new DeviceBusyException("x") { IsRetriable = true, DeviceStateImpact = DeviceStateImpact.None }) };
		await using ServiceProvider provider = NetConfActivityHost.Build(client);

		// Act
		(DurableTaskFailureException failure, string code) = await NetConfActivityHost.FailureOfAsync(() => Verb(verb)(NetConfActivityHost.Activities(provider)).WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.DEVICE_BUSY, code);
		Assert.DoesNotContain("Rollback=Unknown", failure.Message, StringComparison.Ordinal);
	}

	[Theory(Timeout = 30_000)]
	[InlineData("apply-confirmed", DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	[InlineData("apply-change", DeviceErrorCodes.TIMEOUT)]
	public async Task WriteActivities_PastTheActivityTimeout_SayWhetherACommitWasRequested(string verb, string expected)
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
		await using ServiceProvider provider = NetConfActivityHost.Build(client, time: time);

		// Act
		Task running = Verb(verb)(NetConfActivityHost.Activities(provider));
		time.Advance(TimeSpan.FromHours(1));
		(_, string code) = await NetConfActivityHost.FailureOfAsync(() => running.WaitAsync(TestContext.Current.CancellationToken));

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
	public async Task EditActivities_WithAConfigurationThatIsNotElements_AreRefusedBeforeTheDevice(string? config)
	{
		// Arrange
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		INetConfActivities activities = NetConfActivityHost.Activities(provider);

		// Act
		(_, string change) = await NetConfActivityHost.FailureOfAsync(() => activities.ApplyChangeAsync(new NetConfApplyChangeActivityRequestV1(config!)).WaitAsync(TestContext.Current.CancellationToken));
		(_, string confirmed) = await NetConfActivityHost.FailureOfAsync(() => activities.ApplyConfirmedAsync(new NetConfApplyConfirmedActivityRequestV1(config!)).WaitAsync(TestContext.Current.CancellationToken));
		string confirm = DeviceErrorCodes.UNSUPPORTED;
		if (config is not null)
		{
			(_, confirm) = await NetConfActivityHost.FailureOfAsync(() => activities.ConfirmCommitAsync(new NetConfConfirmCommitActivityRequestV1(PERSIST) { ExpectedConfigXml = config }).WaitAsync(TestContext.Current.CancellationToken));
		}

		// Assert
		Assert.Equal([DeviceErrorCodes.UNSUPPORTED, DeviceErrorCodes.UNSUPPORTED, DeviceErrorCodes.UNSUPPORTED], [change, confirmed, confirm]);
		Assert.Empty(client.Calls);
	}

	public static TheoryData<string> Refused { get; } = ["datastore", "operation", "confirm-timeout", "too-long", "persist-null", "persist-short", "persist-characters", "cancel-null", "cancel-short", "cancel-config"];

	[Theory(Timeout = 30_000)]
	[MemberData(nameof(Refused))]
	public async Task WriteActivities_WithAValueThatTheActivityDoesNotTake_AreRefusedBeforeTheDevice(string problem)
	{
		// Arrange
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		INetConfActivities activities = NetConfActivityHost.Activities(provider);
		Func<Task> action = problem switch
		{
			"datastore" => () => activities.ApplyChangeAsync(new NetConfApplyChangeActivityRequestV1(CONFIG) { Target = NetConfActivityDatastore.Startup }).WaitAsync(TestContext.Current.CancellationToken),
			"operation" => () => activities.ApplyChangeAsync(new NetConfApplyChangeActivityRequestV1(CONFIG) { DefaultOperation = (NetConfActivityDefaultOperation)9 }).WaitAsync(TestContext.Current.CancellationToken),
			"confirm-timeout" => () => activities.ApplyConfirmedAsync(new NetConfApplyConfirmedActivityRequestV1(CONFIG) { ConfirmTimeoutSeconds = 0 }).WaitAsync(TestContext.Current.CancellationToken),
			"too-long" => () => activities.ApplyChangeAsync(new NetConfApplyChangeActivityRequestV1($"<a xmlns=\"urn:x\">{new string('x', NetConfActivityConstants.MAX_CONFIG_LENGTH)}</a>")).WaitAsync(TestContext.Current.CancellationToken),
			"persist-null" => () => activities.ConfirmCommitAsync(new NetConfConfirmCommitActivityRequestV1(null!)).WaitAsync(TestContext.Current.CancellationToken),
			"cancel-null" => () => activities.CancelCommitAsync(new NetConfCancelCommitActivityRequestV1(null!)).WaitAsync(TestContext.Current.CancellationToken),
			"cancel-short" => () => activities.CancelCommitAsync(new NetConfCancelCommitActivityRequestV1("short")).WaitAsync(TestContext.Current.CancellationToken),
			"cancel-config" => () => activities.CancelCommitAsync(new NetConfCancelCommitActivityRequestV1(PERSIST) { CancelledConfigXml = "<a" }).WaitAsync(TestContext.Current.CancellationToken),
			"persist-short" => () => activities.ConfirmCommitAsync(new NetConfConfirmCommitActivityRequestV1("short")).WaitAsync(TestContext.Current.CancellationToken),
			_ => () => activities.ConfirmCommitAsync(new NetConfConfirmCommitActivityRequestV1("abcdefghijklmno pqr")).WaitAsync(TestContext.Current.CancellationToken),
		};

		// Act
		(DurableTaskFailureException failure, string code) = await NetConfActivityHost.FailureOfAsync(action);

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
		await using ServiceProvider provider = NetConfActivityHost.Build(client);

		// Act
		(_, string code) = await NetConfActivityHost.FailureOfAsync(() => NetConfActivityHost.Activities(provider).ApplyConfirmedAsync(new NetConfApplyConfirmedActivityRequestV1(CONFIG)).WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, code);
	}

	[Fact(Timeout = 30_000)]
	public async Task WriteActivities_NeverPutThePersistIdInAFailureMessage()
	{
		// Arrange
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromException<NetConfResult>(new DeviceConfigException("refused")) };
		await using ServiceProvider provider = NetConfActivityHost.Build(client);

		// Act
		(DurableTaskFailureException failure, _) = await NetConfActivityHost.FailureOfAsync(() => NetConfActivityHost.Activities(provider).ConfirmCommitAsync(new NetConfConfirmCommitActivityRequestV1(PERSIST)).WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.DoesNotContain(PERSIST, failure.ToString(), StringComparison.Ordinal);
	}
}
