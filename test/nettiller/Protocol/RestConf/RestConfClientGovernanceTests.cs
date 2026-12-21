// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The governance that the endpoint contract cannot show for the client, because its scenario states more than a method of the client does or holds a lease, which the typed methods do not take. Each test makes the call of the
/// client and looks at what the seams and the device saw.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfClientGovernanceTests
{
	private const string HOST = "device.invalid";

	private const string PATH = "ietf-interfaces:interfaces";

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(10);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the write gate is asked once for a YANG Patch, with the intent of every edit.
	/// </summary>
	[Fact]
	public async Task APatchOfSeveralEdits_AsksTheWriteGateOnce_WithEveryIntent()
	{
		await using RestConfContractHarness harness = new();
		harness.Sinks.GateVerdict = RecordingVerdict.Deny;
		RestConfRequest request = new()
		{
			Path = PATH,
			Edits =
			[
				new() { EditId = "a", Operation = RestConfEditOperation.Delete, Target = "/interface=eth0" },
				new() { EditId = "b", Operation = RestConfEditOperation.Delete, Target = "/interface=eth1" },
			],
		};

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => harness.Client.PatchEditsAsync(harness.Target(HOST), request, Token));

		WriteGateRequest asked = Assert.Single(harness.Sinks.GateCalls);
		Assert.Equal([$"restconf delete /data/{PATH}/interface=eth0", $"restconf delete /data/{PATH}/interface=eth1"], asked.Writes.Select(static write => write.Text));
		Assert.Equal(0L, harness.Device.BytesReceived);
	}

	/// <summary>
	/// Verifies that a call that the connection guard refuses connects to nothing and sends nothing.
	/// </summary>
	[Fact]
	public async Task ACallThatTheGuardRefuses_SendsNothing()
	{
		await using RestConfContractHarness harness = new();
		harness.Sinks.GuardVerdict = RecordingVerdict.Deny;

		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => harness.Client.GetAsync(harness.Target(HOST), new() { Path = PATH }, Token));

		Assert.Equal(0, harness.Device.ConnectionsOpened);
		Assert.Equal(0L, harness.Device.BytesReceived);
	}

	/// <summary>
	/// Verifies that RESTCONF, which keeps no connection state, asks the guard for the connect and again for the operation of one call.
	/// </summary>
	[Fact]
	public async Task OneCall_IsGuardedForItsConnectAndItsOperation()
	{
		await using RestConfContractHarness harness = new();

		_ = await harness.Client.GetAsync(harness.Target(HOST), new() { Path = PATH }, Token);

		Assert.Equal(
			[(ConnectionPurpose.Endpoint, "restconf"), (ConnectionPurpose.Endpoint, "restconf")],
			harness.Sinks.GuardCalls.Select(static attempt => (attempt.Purpose, attempt.Protocol!)));
	}

	/// <summary>
	/// Verifies that a read that is cancelled while the device answers ends at once, is audited as failed and gives its slot back.
	/// </summary>
	[Fact]
	public async Task ACancelledRead_ReturnsWithinTheBound()
	{
		await using RestConfContractHarness harness = new();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		TaskCompletionSource received = new(TaskCreationOptions.RunContinuationsAsynchronously);
		harness.Server.Faults.Add(RestConfFault.SlowBody(TimeSpan.FromMinutes(1)), _ => received.TrySetResult());
		Task<RestConfResponse> running = harness.Client.GetAsync(harness.Target(HOST), new() { Path = PATH }, cancel.Token);
		await received.Task.WaitAsync(_bound, Token);

		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(_bound, Token));
		Assert.Contains(harness.Sinks.AuditEvents, static auditEvent => auditEvent.Outcome == AuditOutcome.Failed);
		_ = await harness.Client.GetAsync(harness.Target(HOST), new() { Path = PATH }, Token).WaitAsync(_bound, Token);
	}
}
