// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// What each activity does when the engine delivers it again. The device data that the read-first check compares is what the package client returns for <c>get-config</c> of the running configuration
/// (the <c>data</c> element of RFC 6241 section 7.1); the refusals are the ones of RFC 6241 sections 7.2, 7.5 and 8.4.
/// </summary>
public sealed class NetConfActivityIdempotencyTests
{
	private const string NC = "xmlns:nc=\"urn:ietf:params:xml:ns:netconf:base:1.0\"";

	private const string PERSIST = NetConfActivityTests.PERSIST;

	private static string Data(string content) => $"<data xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\">{content}</data>";

	private static string Create(string body = "<name>eth0</name><mtu>1500</mtu>") => $"<interfaces xmlns=\"urn:x\" {NC}><interface nc:operation=\"create\">{body}</interface></interfaces>";

	private static NetConfApplyChangeActivityRequestV1 Request(string config) => new(config) { IdempotencyKey = "order-7" };

	// The read answers with the data; the write, if the activity goes on to it, succeeds.
	private static NetConfFakeClient Holding(string? data) => new() { Answer = (name, _) => Task.FromResult(name.StartsWith("get-config", StringComparison.Ordinal) ? new NetConfResult { Xml = data } : new NetConfResult()) };

	private static async Task<(NetConfApplyChangeActivityResultV1 Result, NetConfFakeClient Client)> RunAsync(string? data, NetConfApplyChangeActivityRequestV1 request, CancellationToken cancellationToken)
	{
		NetConfFakeClient client = Holding(data);
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		return (await NetConfActivityHost.Activities(provider).ApplyChangeAsync(request).WaitAsync(TestContext.Current.CancellationToken), client);
	}

	[Fact(Timeout = 30_000)]
	public async Task ApplyChangeAsync_ForACreateThatTheDeviceHolds_SucceedsWithoutAnEdit()
	{
		// Arrange: the order of the children and the other entries do not matter.
		string held = Data("""<interfaces xmlns="urn:x"><interface><name>eth1</name></interface><interface><mtu>1500</mtu><name>eth0</name></interface></interfaces>""");

		// Act
		(NetConfApplyChangeActivityResultV1 result, NetConfFakeClient client) = await RunAsync(held, Request(Create()), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result is { AlreadyApplied: true, Executed: false, Committed: false });
		Assert.Equal(["get-config Running"], client.Calls);
		Assert.Equal("""<interfaces xmlns="urn:x" />""", Assert.Single(client.Filters)!.Subtree);
	}

	[Theory(Timeout = 30_000)]
	[InlineData("<interfaces xmlns=\"urn:x\"><interface><name>eth0</name><mtu>9000</mtu></interface></interfaces>")]
	[InlineData("<interfaces xmlns=\"urn:x\"><interface><name>eth0</name><mtu>1500</mtu><description>d</description></interface></interfaces>")]
	[InlineData("<interfaces xmlns=\"urn:x\"><interface><name>eth1</name></interface></interfaces>")]
	[InlineData("<other xmlns=\"urn:y\"/>")]
	[InlineData("<interfaces xmlns=\"urn:x\"><interface><name><part/></name><mtu>1500</mtu></interface></interfaces>")]
	[InlineData("")]
	public async Task ApplyChangeAsync_ForACreateThatTheDeviceDoesNotHold_Proceeds(string held)
	{
		// Act
		(NetConfApplyChangeActivityResultV1 result, NetConfFakeClient client) = await RunAsync(Data(held), Request(Create()), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result is { AlreadyApplied: false, Executed: true });
		Assert.Equal(["get-config Running", "apply-change"], client.Calls);
	}

	[Fact(Timeout = 30_000)]
	public async Task ApplyChangeAsync_ForACreateInAConfigElement_ComparesTheDataUnderIt()
	{
		// Arrange
		string config = $"<config xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\">{Create()}</config>";

		// Act
		(NetConfApplyChangeActivityResultV1 result, _) = await RunAsync(Data("""<interfaces xmlns="urn:x"><interface><name>eth0</name><mtu>1500</mtu></interface></interfaces>"""), Request(config), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.AlreadyApplied);
	}

	[Fact(Timeout = 30_000)]
	public async Task ApplyChangeAsync_ForACreateWithoutData_Proceeds()
	{
		// Act
		(_, NetConfFakeClient client) = await RunAsync(null, Request(Create()), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["get-config Running", "apply-change"], client.Calls);
	}

	[Theory(Timeout = 30_000)]
	[InlineData("delete")]
	[InlineData("remove")]
	[InlineData("replace")]
	public async Task ApplyChangeAsync_ForACreateBesideADestructiveOperation_DoesNotSkip(string operation)
	{
		// Arrange
		string config = $"<a xmlns=\"urn:x\" {NC}><b nc:operation=\"create\"/><c nc:operation=\"{operation}\"/></a>";

		// Act
		(_, NetConfFakeClient client) = await RunAsync(Data("""<a xmlns="urn:x"><b/></a>"""), Request(config), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["apply-change"], client.Calls);
	}

	[Fact(Timeout = 30_000)]
	public async Task ApplyChangeAsync_ForACreateThatSavesToStartupOrReplacesTheDatastore_DoesNotSkip()
	{
		// Arrange
		string held = Data("""<interfaces xmlns="urn:x"><interface><name>eth0</name><mtu>1500</mtu></interface></interfaces>""");

		// Act
		(_, NetConfFakeClient save) = await RunAsync(held, Request(Create()) with { SaveToStartup = true }, TestContext.Current.CancellationToken);
		(_, NetConfFakeClient replace) = await RunAsync(held, Request(Create()) with { DefaultOperation = NetConfActivityDefaultOperation.Replace }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["apply-change"], save.Calls);
		Assert.Equal(["apply-change"], replace.Calls);
	}

	[Fact(Timeout = 30_000)]
	public async Task ApplyChangeAsync_ForAMerge_ReadsNothingAndRunsAgainTheSameWay()
	{
		// Arrange
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		INetConfActivities activities = NetConfActivityHost.Activities(provider);

		// Act
		_ = await activities.ApplyChangeAsync(new NetConfApplyChangeActivityRequestV1(NetConfActivityTests.CONFIG)).WaitAsync(TestContext.Current.CancellationToken);
		_ = await activities.ApplyChangeAsync(new NetConfApplyChangeActivityRequestV1(NetConfActivityTests.CONFIG)).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["apply-change", "apply-change"], client.Calls);
	}

	[Theory(Timeout = 30_000)]
	[InlineData(null)]
	[InlineData(" ")]
	[InlineData("long")]
	public async Task EditActivities_ForACreateWithoutAUsableKey_AreRefusedBeforeTheDevice(string? key)
	{
		// Arrange
		string? value = key == "long" ? new string('k', NetConfActivityConstants.MAX_IDEMPOTENCY_KEY_LENGTH + 1) : key;
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		INetConfActivities activities = NetConfActivityHost.Activities(provider);

		// Act
		(_, string change) = await NetConfActivityHost.FailureOfAsync(() => activities.ApplyChangeAsync(new NetConfApplyChangeActivityRequestV1(Create()) { IdempotencyKey = value }).WaitAsync(TestContext.Current.CancellationToken));
		(_, string confirmed) = await NetConfActivityHost.FailureOfAsync(() => activities.ApplyConfirmedAsync(new NetConfApplyConfirmedActivityRequestV1(Create()) { IdempotencyKey = value }).WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal([DeviceErrorCodes.UNSUPPORTED, DeviceErrorCodes.UNSUPPORTED], [change, confirmed]);
		Assert.Empty(client.Calls);
	}

	private static TaskContext Run(string instance = "order-7", string? execution = "0f8fad5bd9cb469fa165f3bd5ae8a1b2") =>
		new(new OrchestrationInstance { InstanceId = instance, ExecutionId = execution });

	private static async Task<NetConfFakeClient> ApplyConfirmedAsync(CancellationToken cancellationToken, params (NetConfApplyConfirmedActivityRequestV1 Request, TaskContext? Context)[] deliveries)
	{
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		foreach ((NetConfApplyConfirmedActivityRequestV1 request, TaskContext? context) in deliveries)
		{
			_ = await NetConfActivityHost.Activities(provider).ApplyConfirmedAsync(request, context).WaitAsync(cancellationToken);
		}

		return client;
	}

	[Fact(Timeout = 30_000)]
	public async Task ApplyConfirmedAsync_DeliveredAgain_AsksToContinueTheSameToken()
	{
		// Arrange: a delivery repeats the input and the execution; the request is read again from the history, so it is a new object.
		NetConfApplyConfirmedActivityRequestV1 request = new(NetConfActivityTests.CONFIG);

		// Act
		NetConfFakeClient client = await ApplyConfirmedAsync(TestContext.Current.CancellationToken, (request, Run()), (request with { }, Run()));

		// Assert
		Assert.All(client.Edits, static edit => Assert.True(edit.ContinuePending));
		Assert.Matches(@"^[A-Za-z0-9_\-]{43}$", client.Edits[0].PersistToken!);
		Assert.Equal(client.Edits[0].PersistToken, client.Edits[1].PersistToken);
	}

	[Fact(Timeout = 30_000)]
	public async Task ApplyConfirmedAsync_ForAnotherExecutionOrRequest_UsesAnotherToken()
	{
		// Arrange
		NetConfApplyConfirmedActivityRequestV1 request = new(NetConfActivityTests.CONFIG);

		// Act
		NetConfFakeClient client = await ApplyConfirmedAsync(
			TestContext.Current.CancellationToken,
			(request, Run()),
			(request, Run(instance: "order-8")),
			(request, Run(execution: "7c9e6679742540de944be07fc1f90ae7")),
			(request with { Connection = new DeviceConnectionOverrideV2(NetConfActivityHost.HOST) }, Run()),
			(request with { ConfigXml = """<a xmlns="urn:x"><b>2</b></a>""" }, Run()));

		// Assert
		Assert.Equal(5, client.Edits.Select(static edit => edit.PersistToken).Distinct().Count());
	}

	[Theory(Timeout = 30_000)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ApplyConfirmedAsync_WithoutAnExecution_LeavesTheTokenToTheClient(bool withContext)
	{
		// Act
		NetConfFakeClient client = await ApplyConfirmedAsync(TestContext.Current.CancellationToken, (new NetConfApplyConfirmedActivityRequestV1(NetConfActivityTests.CONFIG), withContext ? Run(execution: null) : null));

		// Assert
		NetConfEditRequest edit = Assert.Single(client.Edits);
		Assert.Null(edit.PersistToken);
		Assert.False(edit.ContinuePending);
	}

	private static NetConfFakeClient RefusingConfirm(string? data) => new()
	{
		Answer = (name, _) => name == "confirm-commit"
			? Task.FromException<NetConfResult>(new DeviceConfigException("invalid-value"))
			: Task.FromResult(new NetConfResult { Xml = data }),
	};

	[Fact(Timeout = 30_000)]
	public async Task ConfirmCommitAsync_ForACommitThatWasConfirmedAlready_SucceedsWhenTheDataIsThere()
	{
		// Arrange
		NetConfFakeClient client = RefusingConfirm(Data("""<a xmlns="urn:x"><b>1</b><z>2</z></a>"""));
		await using ServiceProvider provider = NetConfActivityHost.Build(client);

		// Act
		NetConfConfirmCommitActivityResultV1 result = await NetConfActivityHost.Activities(provider).ConfirmCommitAsync(new NetConfConfirmCommitActivityRequestV1(PERSIST) { ExpectedConfigXml = NetConfActivityTests.CONFIG }).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result is { AlreadyConfirmed: true, Committed: true, Executed: false });
		Assert.Equal(["confirm-commit", "get-config Running"], client.Calls);
	}

	[Theory(Timeout = 30_000)]
	[InlineData("<a xmlns=\"urn:x\"><b>9</b></a>", NetConfActivityTests.CONFIG)]
	[InlineData(null, NetConfActivityTests.CONFIG)]
	[InlineData("<a xmlns=\"urn:x\"><b>1</b></a>", "<a xmlns=\"urn:x\" xmlns:nc=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><b nc:operation=\"delete\">1</b></a>")]
	[InlineData("<a xmlns=\"urn:x\"><b>1</b></a>", null)]
	public async Task ConfirmCommitAsync_ForARefusedCommitThatTheReadCannotProve_Fails(string? held, string? expected)
	{
		// Arrange
		await using ServiceProvider provider = NetConfActivityHost.Build(RefusingConfirm(held is null ? null : Data(held)));

		// Act
		(_, string code) = await NetConfActivityHost.FailureOfAsync(() => NetConfActivityHost.Activities(provider).ConfirmCommitAsync(new NetConfConfirmCommitActivityRequestV1(PERSIST) { ExpectedConfigXml = expected }).WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, code);
	}

	[Fact(Timeout = 30_000)]
	public async Task DiscardChangesAsync_RunsAgainTheSameWay()
	{
		// Arrange
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		INetConfActivities activities = NetConfActivityHost.Activities(provider);

		// Act
		_ = await activities.DiscardChangesAsync(new NetConfDiscardChangesActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken);
		_ = await activities.DiscardChangesAsync(new NetConfDiscardChangesActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["discard-changes", "discard-changes"], client.Calls);
	}

	private static NetConfFakeClient RefusingCancel(string? data) => new()
	{
		Answer = (name, _) => name == "cancel-commit"
			? Task.FromException<NetConfResult>(new DeviceConfigException("invalid-value"))
			: Task.FromResult(new NetConfResult { Xml = data }),
	};

	// The commit that was cancelled, or reverted by its timeout, has no token any more; the running configuration does not hold the change.
	[Theory(Timeout = 30_000)]
	[InlineData("<a xmlns=\"urn:x\"><b>9</b></a>")]
	[InlineData(null)]
	public async Task CancelCommitAsync_ForARefusedCancelWhenTheChangeIsNotThere_Succeeds(string? held)
	{
		// Arrange
		NetConfFakeClient client = RefusingCancel(held is null ? "<data xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"/>" : Data(held));
		await using ServiceProvider provider = NetConfActivityHost.Build(client);

		// Act
		NetConfCancelCommitActivityResultV1 result = await NetConfActivityHost.Activities(provider).CancelCommitAsync(new NetConfCancelCommitActivityRequestV1(PERSIST) { CancelledConfigXml = NetConfActivityTests.CONFIG }).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result is { AlreadyCancelled: true, Executed: false });
		Assert.Equal(["cancel-commit", "get-config Running"], client.Calls);
	}

	// A change that is there was confirmed or is still pending under another id: a refusal of the cancel is never a success then.
	[Theory(Timeout = 30_000)]
	[InlineData("<a xmlns=\"urn:x\"><b>1</b></a>", NetConfActivityTests.CONFIG)]
	[InlineData("<a xmlns=\"urn:x\"><b>9</b></a>", "<a xmlns=\"urn:x\" xmlns:nc=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><b nc:operation=\"delete\">1</b></a>")]
	[InlineData("<a xmlns=\"urn:x\"><b>9</b></a>", null)]
	[InlineData(null, NetConfActivityTests.CONFIG)]
	public async Task CancelCommitAsync_ForARefusedCancelThatTheReadCannotProve_Fails(string? held, string? cancelled)
	{
		// Arrange
		await using ServiceProvider provider = NetConfActivityHost.Build(RefusingCancel(held is null ? null : Data(held)));

		// Act
		(_, string code) = await NetConfActivityHost.FailureOfAsync(() => NetConfActivityHost.Activities(provider).CancelCommitAsync(new NetConfCancelCommitActivityRequestV1(PERSIST) { CancelledConfigXml = cancelled }).WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, code);
	}
}
