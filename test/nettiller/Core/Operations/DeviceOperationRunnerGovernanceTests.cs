// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental operation runner

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The checks of the runner before anything is claimed or connected, beyond those that the contract scenarios make: what the write gate is told, how its failures deny, who the actor is, and that a refused operation claims no slot.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOperationRunnerGovernanceTests
{
	private static readonly DeviceOperationSpec _commit = new()
	{
		Name = "echo.commit",
		Access = DeviceOperationAccess.Control,
		Writes =
		[
			new() { Kind = WriteKind.Operation, Text = "echo lock" },
			new() { Kind = WriteKind.Commit, Text = "echo commit", Commit = new CommitDetail { Label = "change-1", Confirmed = true } },
		],
	};

	/// <summary>
	/// Verifies that a refusal by a command policy claims no slot, connects nothing and runs no work.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenAPolicyDenies_ClaimsNothingAndNeverRunsTheWork()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		rig.Sinks.PolicyVerdict = RecordingVerdict.Deny;
		int ran = 0;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await rig.Runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Write, (_, _) => ValueTask.FromResult(Interlocked.Increment(ref ran)), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal($"The request was refused by the command policy (reason code: {RecordingSinks.DENIED_CODE}). Nothing was sent to the device.", refusal.Message);
		Assert.Equal(0, ran);
		Assert.Empty(rig.Leases.Requests);
		Assert.Equal(0, rig.Device.ConnectionsOpened);
		Assert.Empty(rig.Sinks.GateCalls);
	}

	/// <summary>
	/// Verifies that the write gate sees one request with every intent, the commit details and the operation.
	/// </summary>
	[Fact]
	public async Task RunAsync_AsksTheWriteGateOnce_WithTheIntentsAndTheOperation()
	{
		// Arrange
		await using OperationRunnerRig rig = new();

		// Act
		_ = await rig.Runner.RunAsync(rig.NewRequest(), _commit, OperationRunnerRig.WriteWork, TestContext.Current.CancellationToken);

		// Assert
		WriteGateRequest asked = Assert.Single(rig.Sinks.GateCalls);
		Assert.Equal([WriteKind.Operation, WriteKind.Commit], asked.Writes.Select(static write => write.Kind));
		Assert.Equal(_commit.Writes[1].Commit, asked.Writes[1].Commit);
		Assert.Equal("linux", asked.DeviceType);
		Assert.NotNull(asked.Operation);
		Assert.Equal(DeviceOperationKind.Management, asked.Operation.Kind);
		Assert.Equal("echo.commit", asked.Operation.OperationName);
		Assert.Equal(DeviceOperationAccess.Control, asked.Operation.Access);
		Assert.Equal("echo", asked.Operation.Protocol);
	}

	/// <summary>
	/// Verifies that a read is not asked of the write gate.
	/// </summary>
	[Fact]
	public async Task RunAsync_OfARead_DoesNotAskTheWriteGate()
	{
		// Arrange
		await using OperationRunnerRig rig = new();

		// Act
		_ = await rig.Runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(rig.Sinks.GateCalls);
	}

	/// <summary>
	/// Verifies that a gate that throws denies the operation, with the reason code of a failed gate, before anything is connected.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheWriteGateThrows_Denies()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		rig.Sinks.GateVerdict = RecordingVerdict.Throw;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await rig.Runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Write, OperationRunnerRig.WriteWork, TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("gate.failed", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(0, rig.Device.ConnectionsOpened);
		Assert.Equal("gate.failed", Assert.Single(rig.Sinks.AuditEvents, static audit => audit.Outcome == AuditOutcome.Denied).ReasonCode);
	}

	/// <summary>
	/// Verifies that a gate that does not answer within the time limit of a governance call denies the operation.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheWriteGateDoesNotAnswer_Denies()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		IDeviceOperationRunner runner = rig.Build(
			services => services.AddSingleton<ISessionWriteGate>(new SilentWriteGate()),
			static options => options.GovernanceCallTimeout = TimeSpan.FromMilliseconds(100)).GetRequiredService<IDeviceOperationRunner>();

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Write, OperationRunnerRig.WriteWork, TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains(ReasonCodes.TIMED_OUT_CODE, refusal.Message, StringComparison.Ordinal);
		Assert.Equal(0, rig.Device.ConnectionsOpened);
	}

	/// <summary>
	/// Verifies that a dry run is asked of the write gate, as that of a configuration send is, and connects nothing whether the gate allows it or not.
	/// </summary>
	/// <param name="verdict">What the gate answers.</param>
	[Theory]
	[InlineData(RecordingVerdict.Allow)]
	[InlineData(RecordingVerdict.Deny)]
	public async Task RunAsync_DryRun_IsJudgedByTheWriteGate(RecordingVerdict verdict)
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		rig.Sinks.GateVerdict = verdict;

		// Act
		Exception? failure = await Record.ExceptionAsync(
			async () => await rig.Runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Write with { DryRun = true, PlannedText = "planned" }, OperationRunnerRig.WriteWork, TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(verdict == RecordingVerdict.Deny, failure is DeviceUnsupportedException);
		_ = Assert.Single(rig.Sinks.GateCalls);
		Assert.Equal(0, rig.Device.ConnectionsOpened);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that the actor is that of the target, else that of the ambient scope, as for a client call.
	/// </summary>
	[Fact]
	public async Task RunAsync_NamesTheActorOfTheTargetBeforeTheAmbientOne()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		DeviceEndpointRequest request = rig.NewRequest();
		using IDisposable ambient = ActorScope.Begin(new OperationActor("ambient-fake"));

		// Act
		_ = await rig.Runner.RunAsync(request, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, testToken);
		_ = await rig.Runner.RunAsync(request with { Target = request.Target with { Actor = new OperationActor("target-fake") } }, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, testToken);

		// Assert
		Assert.Equal(["ambient-fake", "target-fake"], rig.Sinks.AuditEvents.Select(static audit => audit.Actor));
	}

	/// <summary>
	/// Verifies that a spec that breaks a rule is refused before anything is asked or claimed.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithAnInvalidSpec_ThrowsBeforeAnythingIsAsked()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		DeviceOperationSpec spec = OperationRunnerRig.Write with { Writes = [] };

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			async () => await rig.Runner.RunAsync(rig.NewRequest(), spec, OperationRunnerRig.WriteWork, TestContext.Current.CancellationToken));

		// Assert
		Assert.StartsWith(DeviceOperationRunner.INVALID_SPEC_MESSAGE, exception.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Sinks.PolicyCalls);
		Assert.Empty(rig.Leases.Requests);
	}

	private sealed class SilentWriteGate : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) =>
			new(new TaskCompletionSource<CommandPolicyDecision>().Task);
	}
}
