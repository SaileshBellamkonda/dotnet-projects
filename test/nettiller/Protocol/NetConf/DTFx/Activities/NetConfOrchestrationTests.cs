// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// The confirmed apply with its read-back on the in-process engine: the change that is there is confirmed, one that is not is cancelled, and each failure ends in a result with its closed code.
/// </summary>
public sealed class NetConfOrchestrationTests
{
	private const string CONFIG = """<system xmlns="urn:x"><name>new</name></system>""";

	internal static NetConfApplyWithVerificationInputV1 Apply => new(CONFIG);

	private static string Data(string inner) => $"""<data xmlns="urn:ietf:params:xml:ns:netconf:base:1.0">{inner}</data>""";

	// The device: the confirmed commit answers with a token, and the read-back with what the test says the device holds.
	internal static Func<string, CancellationToken, Task<NetConfResult>> Device(string held = CONFIG, string? failing = null, Exception? failure = null) =>
		(call, _) => call == failing
			? Task.FromException<NetConfResult>(failure!)
			: Task.FromResult(call switch
			{
				"apply-confirmed" => new NetConfResult { PersistId = "persist-0123456789" },
				"get-config Running" => new NetConfResult { Xml = Data(held) },
				_ => new NetConfResult(),
			});

	private static string[] Scheduled(NetConfOrchestrationRun run) => [.. run.History.OfType<TaskScheduledEvent>().Select(static scheduled => scheduled.Name!)];

	private static async Task<(NetConfOrchestrationRun Run, NetConfFakeClient Client)> RunAsync(Func<string, CancellationToken, Task<NetConfResult>> device, CancellationToken cancellationToken, NetConfApplyWithVerificationInputV1? input = null)
	{
		await using NetConfOrchestrationHost host = await NetConfOrchestrationHost.StartAsync(cancellationToken);
		host.Client.Answer = device;
		NetConfOrchestrationRun run = await host.RunAsync(input ?? Apply, TimeSpan.Zero, cancellationToken);
		return (run, host.Client);
	}

	/// <summary>The device holds the change, so it is confirmed. The activity took the persist token from the execution, through the engine.</summary>
	[Fact(Timeout = 90_000)]
	public async Task Apply_WhenTheDeviceHoldsTheChange_Confirms()
	{
		(NetConfOrchestrationRun run, NetConfFakeClient client) = await RunAsync(Device(), TestContext.Current.CancellationToken);

		Assert.Equal((NetConfApplyWithVerificationOutcome.Confirmed, null, null), (run.Result!.Outcome, run.Result.Code, run.Result.CancelCode));
		Assert.Equal(["NetConf/ApplyConfirmed", "NetConf/GetConfig", "NetConf/ConfirmCommit"], Scheduled(run));
		Assert.Equal(["apply-confirmed", "get-config Running", "confirm-commit"], client.Calls);
		NetConfEditRequest edit = Assert.Single(client.Edits);
		Assert.True(edit.ContinuePending);
		Assert.Equal(43, edit.PersistToken!.Length);
		Assert.Equal(["persist-0123456789"], client.PersistIds);
		Assert.Equal(TimeSpan.FromSeconds(120), Assert.Single(client.ConfirmTimeouts));
		Assert.Contains("<system", client.Filters[0]!.Subtree, StringComparison.Ordinal);
	}

	/// <summary>A read-back without the change cancels the commit.</summary>
	[Fact(Timeout = 90_000)]
	public async Task Apply_WhenTheDeviceDoesNotHoldTheChange_Cancels()
	{
		(NetConfOrchestrationRun run, NetConfFakeClient client) = await RunAsync(Device("""<system xmlns="urn:x"><name>old</name></system>"""), TestContext.Current.CancellationToken);

		Assert.Equal((NetConfApplyWithVerificationOutcome.Cancelled, null, null), (run.Result!.Outcome, run.Result.Code, run.Result.CancelCode));
		Assert.Equal(["apply-confirmed", "get-config Running", "cancel-commit"], client.Calls);
		Assert.Equal(["persist-0123456789"], client.PersistIds);
	}

	/// <summary>The expected configuration, not the change, is what the read-back is compared with when the caller names one.</summary>
	[Fact(Timeout = 90_000)]
	public async Task Apply_WithAnExpectedConfiguration_ComparesWithIt()
	{
		NetConfApplyWithVerificationInputV1 input = Apply with
		{
			ConfigXml = """<system xmlns="urn:x" xmlns:nc="urn:ietf:params:xml:ns:netconf:base:1.0"><motd nc:operation="delete"/></system>""",
			ExpectedConfigXml = CONFIG,
		};

		(NetConfOrchestrationRun run, _) = await RunAsync(Device(), TestContext.Current.CancellationToken, input);

		Assert.Equal(NetConfApplyWithVerificationOutcome.Confirmed, run.Result!.Outcome);
	}

	/// <summary>What the read-back proves: a create as the whole element, values below lists, and a change wrapped in <c>config</c>; no data and a missing value prove nothing.</summary>
	/// <param name="change">The change.</param>
	/// <param name="held">What the device holds, or <see langword="null"/> when the reply holds no data.</param>
	/// <param name="confirmed">Whether the change is confirmed.</param>
	[Theory(Timeout = 90_000)]
	[InlineData("""<users xmlns="urn:x" xmlns:nc="urn:ietf:params:xml:ns:netconf:base:1.0"><user nc:operation="create"><role>a</role><name>b</name></user></users>""", """<users xmlns="urn:x"><user><name>b</name><role>a</role></user></users>""", true)]
	[InlineData("""<users xmlns="urn:x" xmlns:nc="urn:ietf:params:xml:ns:netconf:base:1.0"><user nc:operation="create"><name>b</name></user></users>""", """<users xmlns="urn:x"><user><name>b</name><role>a</role></user></users>""", false)]
	[InlineData("""<config xmlns="urn:ietf:params:xml:ns:netconf:base:1.0"><system xmlns="urn:x"><name>new</name></system></config>""", CONFIG, true)]
	[InlineData(CONFIG, """<system xmlns="urn:x"/>""", false)]
	[InlineData("""<config><system xmlns="urn:x"><name>new</name></system></config>""", CONFIG, true)]
	[InlineData(CONFIG, null, false)]
	public async Task Apply_ComparesTheReadBackWithTheChange(string change, string? held, bool confirmed)
	{
		NetConfApplyWithVerificationInputV1 input = Apply with { ConfigXml = change, IdempotencyKey = "once" };
		Func<string, CancellationToken, Task<NetConfResult>> device = held is null
			? static (call, _) => Task.FromResult(call == "apply-confirmed" ? new NetConfResult { PersistId = "persist-0123456789" } : new NetConfResult())
			: Device(held);

		(NetConfOrchestrationRun run, _) = await RunAsync(device, TestContext.Current.CancellationToken, input);

		Assert.Equal(confirmed ? NetConfApplyWithVerificationOutcome.Confirmed : NetConfApplyWithVerificationOutcome.Cancelled, run.Result!.Outcome);
	}

	/// <summary>A change that was not applied ends with its code and nothing else is sent.</summary>
	[Fact(Timeout = 90_000)]
	public async Task Apply_WhenTheChangeFails_ReportsItsCode()
	{
		(NetConfOrchestrationRun run, NetConfFakeClient client) = await RunAsync(Device(failing: "apply-confirmed", failure: new DeviceConfigException("refused")), TestContext.Current.CancellationToken);

		Assert.Equal((NetConfApplyWithVerificationOutcome.NotApplied, DeviceErrorCodes.CONFIG_REJECTED), (run.Result!.Outcome, run.Result.Code));
		Assert.Equal(["apply-confirmed"], client.Calls);
	}

	/// <summary>A read-back that fails cancels the commit, after the retries that the failure allows.</summary>
	/// <param name="retriable">Whether the failure may be retried.</param>
	/// <param name="reads">How often the read is sent.</param>
	[Theory(Timeout = 90_000)]
	[InlineData(false, 1)]
	[InlineData(true, 3)]
	public async Task Apply_WhenTheReadBackFails_Cancels(bool retriable, int reads)
	{
		Exception failure = retriable ? new DeviceBusyException("busy") { IsRetriable = true } : new DeviceProtocolException("refused");

		(NetConfOrchestrationRun run, NetConfFakeClient client) = await RunAsync(Device(failing: "get-config Running", failure: failure), TestContext.Current.CancellationToken);

		Assert.Equal(NetConfApplyWithVerificationOutcome.Cancelled, run.Result!.Outcome);
		Assert.Equal(retriable ? DeviceErrorCodes.DEVICE_BUSY : DeviceErrorCodes.PROTOCOL_ERROR, run.Result.Code);
		Assert.Equal(reads, client.Calls.Count(static call => call == "get-config Running"));
		Assert.Equal("cancel-commit", client.Calls[^1]);
	}

	/// <summary>A device that refuses the cancel, as it does for a commit that is gone already, and does not hold the change has reverted it.</summary>
	[Fact(Timeout = 90_000)]
	public async Task Apply_WhenTheCancelIsRefusedAndTheChangeIsNotThere_IsCancelled()
	{
		(NetConfOrchestrationRun run, NetConfFakeClient client) = await RunAsync(Device("""<system xmlns="urn:x"><name>old</name></system>""", "cancel-commit", new DeviceConfigException("invalid-value")), TestContext.Current.CancellationToken);

		Assert.Equal((NetConfApplyWithVerificationOutcome.Cancelled, null, null), (run.Result!.Outcome, run.Result.Code, run.Result.CancelCode));
		Assert.Equal(["apply-confirmed", "get-config Running", "cancel-commit", "get-config Running"], client.Calls);
	}

	/// <summary>A cancel or a confirmation that fails leaves the commit to its timeout, and the result says which call failed.</summary>
	/// <param name="failing">The call that fails.</param>
	/// <param name="held">The value that the read-back shows.</param>
	[Theory(Timeout = 90_000)]
	[InlineData("cancel-commit", "old")]
	[InlineData("confirm-commit", "new")]
	public async Task Apply_WhenTheCommitCannotBeSettled_IsUnresolved(string failing, string held)
	{
		(NetConfOrchestrationRun run, _) = await RunAsync(Device($"""<system xmlns="urn:x"><name>{held}</name></system>""", failing, new DeviceConnectionException("lost")), TestContext.Current.CancellationToken);

		Assert.Equal(NetConfApplyWithVerificationOutcome.Unresolved, run.Result!.Outcome);
		Assert.Equal(failing == "confirm-commit" ? (DeviceErrorCodes.CONNECT_FAILED, null) : (null, DeviceErrorCodes.CONNECT_FAILED), (run.Result.Code, run.Result.CancelCode));
	}

	/// <summary>A dry run of nothing to check is refused before any activity: a change that cannot be proven needs the expected configuration.</summary>
	/// <param name="config">The change.</param>
	/// <param name="expected">The expected configuration.</param>
	[Theory(Timeout = 90_000)]
	[InlineData("""<system xmlns="urn:x" xmlns:nc="urn:ietf:params:xml:ns:netconf:base:1.0"><motd nc:operation="delete"/></system>""", null)]
	[InlineData("<system><name>a</name></system>", null)]
	[InlineData("", null)]
	[InlineData(CONFIG, "<a")]
	[InlineData(CONFIG, "text")]
	public async Task Apply_ThatCannotBeVerified_FailsBeforeAnyActivity(string config, string? expected)
	{
		(NetConfOrchestrationRun run, NetConfFakeClient client) = await RunAsync(Device(), TestContext.Current.CancellationToken, Apply with { ConfigXml = config, ExpectedConfigXml = expected });

		Assert.Null(run.Result);
		Assert.Empty(Scheduled(run));
		Assert.Empty(client.Calls);
	}

	/// <summary>An expected configuration over the limit is refused like any other that cannot be read.</summary>
	[Fact(Timeout = 90_000)]
	public async Task Apply_WithAnExpectedConfigurationOverTheLimit_FailsBeforeAnyActivity()
	{
		NetConfApplyWithVerificationInputV1 input = Apply with { ExpectedConfigXml = new string('a', NetConfActivityConstants.MAX_CONFIG_LENGTH + 1) };

		(NetConfOrchestrationRun run, NetConfFakeClient client) = await RunAsync(Device(), TestContext.Current.CancellationToken, input);

		Assert.Null(run.Result);
		Assert.Empty(client.Calls);
	}

	/// <summary>Registering twice registers once.</summary>
	[Fact]
	public void AddNetTillerNetConfOrchestrations_Twice_RegistersOnce()
	{
		ServiceCollection services = NetConfActivityHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerNetConfOrchestrations().AddNetTillerNetConfOrchestrations());

		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ObjectCreator<TaskOrchestration>));
		_ = Assert.Throws<ArgumentNullException>(static () => NetConfDTFxDurableTaskWorkerBuilderExtensions.AddNetTillerNetConfOrchestrations(null!));
	}
}
