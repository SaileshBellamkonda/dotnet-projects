// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests drive the experimental operation runner

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The guards of a protocol that keeps no connection state: each operation is one attempt, asked about before the work and told how the work ended, and a connect that succeeds counts for nothing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOperationRunnerGuardEveryOperationTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static OperationRunnerRig Rig(bool stateless = true) => new()
	{
		Descriptor = new DeviceEndpointDescriptor { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token, GuardEveryOperation = stateless },
	};

	private static IDeviceOperationRunner RunnerOf(OperationRunnerRig rig, IConnectionGuard guard) => rig.Build(services => services.AddSingleton(guard)).GetRequiredService<IDeviceOperationRunner>();

	[Fact]
	public async Task RunAsync_OfAStatelessProtocol_GuardsEachOperationAsOneAttempt()
	{
		// Arrange
		await using OperationRunnerRig rig = Rig();
		RecordingGuard guard = new();
		IDeviceOperationRunner runner = RunnerOf(rig, guard);
		await using DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);

		// Act
		_ = await runner.RunAsync(lease, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct);
		_ = await runner.RunAsync(lease, OperationRunnerRig.Write, OperationRunnerRig.WriteWork, Ct);

		// Assert
		(ConnectionAttempt Attempt, ConnectionAttemptResult Result)[] operations = guard.Of(DeviceOperationKind.Management);
		Assert.Equal(2, operations.Length);
		Assert.All(operations, operation =>
		{
			Assert.Equal(1, operation.Attempt.Number);
			Assert.Equal(1, operation.Attempt.MaxAttempts);
			Assert.Equal(ConnectionPurpose.Endpoint, operation.Attempt.Purpose);
			Assert.Equal("echo", operation.Attempt.Protocol);
			Assert.Equal(guard.Of(DeviceOperationKind.Open)[0].Attempt.CredentialFingerprint, operation.Attempt.CredentialFingerprint);
			Assert.Equal(ConnectionAttemptResult.Connected, operation.Result);
		});
	}

	// A connect that succeeds says nothing about the device of a protocol that keeps no connection, so it takes no token and clears no circuit or lockout count.
	[Fact]
	public async Task RunAsync_OfAStatelessProtocol_TellsTheGuardsThatASuccessfulConnectWasNotAnAttempt()
	{
		// Arrange
		await using OperationRunnerRig rig = Rig();
		RecordingGuard guard = new();
		IDeviceOperationRunner runner = RunnerOf(rig, guard);

		// Act: a protocol that keeps no connection is not pooled, so each of these calls connects.
		_ = await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct);
		_ = await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct);

		// Assert
		Assert.Equal([ConnectionAttemptResult.NotAttempted, ConnectionAttemptResult.Connected, ConnectionAttemptResult.NotAttempted, ConnectionAttemptResult.Connected], guard.Results);
	}

	[Fact]
	public async Task RunAsync_OfAStatelessProtocol_TellsTheGuardsThatAConnectFailed()
	{
		// Arrange
		await using OperationRunnerRig rig = Rig();
		RecordingGuard guard = new();
		IDeviceOperationRunner runner = RunnerOf(rig, guard);
		DeviceEndpointRequest request = rig.NewRequest() with { Connect = static (_, _) => throw new DeviceConnectionException("failure-fake") };

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await runner.RunAsync(request, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct));

		// Assert
		Assert.Equal([ConnectionAttemptResult.Failed], guard.Results);
	}

	[Fact]
	public async Task RunAsync_WhenAGuardRefusesTheOperation_RunsNoWorkAndLeavesTheConnectionUsable()
	{
		// Arrange
		await using OperationRunnerRig rig = Rig();
		RecordingGuard guard = new();
		IDeviceOperationRunner runner = RunnerOf(rig, guard);
		await using DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);
		guard.Refuses = static _ => true;
		int works = 0;

		// Act
		DeviceBusyException refusal = await Assert.ThrowsAsync<DeviceBusyException>(async () => await runner.RunAsync(lease, OperationRunnerRig.Write, (_, _) => ValueTask.FromResult(++works), Ct));
		long bytes = rig.Device.BytesReceived;
		guard.Refuses = null;
		_ = await runner.RunAsync(lease, OperationRunnerRig.Write, OperationRunnerRig.WriteWork, Ct);

		// Assert
		Assert.Contains("guard.test", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(0, works);
		Assert.Equal(0, bytes);
		Assert.True(rig.Device.BytesReceived > 0);
		Assert.Equal(1, rig.Device.ConnectionsOpened);
	}

	// A call that opens its own connection is asked about the connect and then about the operation.
	[Fact]
	public async Task RunAsync_WhenAGuardRefusesTheOperationOfAOneShotCall_SendsNothing()
	{
		// Arrange
		await using OperationRunnerRig rig = Rig();
		int questions = 0;
		RecordingGuard guard = new() { Refuses = _ => ++questions == 2 };
		IDeviceOperationRunner runner = RunnerOf(rig, guard);
		int works = 0;

		// Act
		_ = await Assert.ThrowsAsync<DeviceBusyException>(async () => await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Write, (_, _) => ValueTask.FromResult(++works), Ct));

		// Assert
		Assert.Equal(2, questions);
		Assert.Equal(0, works);
		Assert.Equal(0, rig.Device.BytesReceived);
		Assert.Equal(1, rig.Device.ConnectionsOpened);
	}

	[Fact]
	public async Task RunAsync_OfAStatefulProtocol_AsksTheGuardsAboutTheConnectOnly()
	{
		// Arrange
		await using OperationRunnerRig rig = Rig(stateless: false);
		RecordingGuard guard = new();
		IDeviceOperationRunner runner = RunnerOf(rig, guard);
		await using DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);

		// Act
		_ = await runner.RunAsync(lease, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct);
		_ = await runner.RunAsync(lease, OperationRunnerRig.Write, OperationRunnerRig.WriteWork, Ct);

		// Assert
		Assert.Equal([ConnectionAttemptResult.Connected], guard.Results);
		Assert.Equal(DeviceOperationKind.Open, Assert.Single(guard.Of(DeviceOperationKind.Open)).Attempt.Operation.Kind);
	}

	// The outcome of the work is the outcome of the attempt, with the kind of its failure.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RunAsync_WhenTheWorkFails_TellsTheGuardsTheClassifiedFailure(bool onALease)
	{
		// Arrange
		await using OperationRunnerRig rig = Rig();
		RecordingGuard guard = new();
		IDeviceOperationRunner runner = RunnerOf(rig, guard);
		static ValueTask<int> FailAsync(DeviceOperationScope scope, CancellationToken token) => throw new DeviceConnectionException("failure-fake");

		// Act
		if (onALease)
		{
			await using DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);
			_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await runner.RunAsync(lease, OperationRunnerRig.Read, FailAsync, Ct));
		}
		else
		{
			_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, FailAsync, Ct));
		}

		// Assert
		ConnectionAttemptOutcome outcome = guard.Outcomes[^1];
		Assert.Equal(ConnectionAttemptResult.Failed, outcome.Result);
		Assert.Equal(NetTillerFailureKind.ConnectFailed, outcome.FailureKind);
	}

	// Policy and the write gate come first, and a dry run contacts no device.
	[Fact]
	public async Task RunAsync_ThatIsRefusedByTheGateOrIsADryRun_AsksNoGuardAboutTheOperation()
	{
		// Arrange
		await using OperationRunnerRig rig = Rig();
		RecordingGuard guard = new();
		IDeviceOperationRunner runner = RunnerOf(rig, guard);
		await using DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);
		DeviceOperationSpec dryRun = OperationRunnerRig.Write with { DryRun = true, PlannedText = "echo set /a" };

		// Act
		_ = await runner.RunAsync(lease, dryRun, OperationRunnerRig.WriteWork, Ct);
		rig.Sinks.GateVerdict = RecordingVerdict.Deny;
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await runner.RunAsync(lease, OperationRunnerRig.Write, OperationRunnerRig.WriteWork, Ct));

		// Assert
		Assert.Empty(guard.Of(DeviceOperationKind.Management));
	}

	[Fact]
	public async Task RunAsync_OfAStatelessProtocol_InAContainerWithoutGuards_RunsTheWork()
	{
		// Arrange
		await using OperationRunnerRig rig = Rig();
		IDeviceOperationRunner runner = rig.Build(static services => services.RemoveAll<IConnectionGuard>()).GetRequiredService<IDeviceOperationRunner>();

		// Act
		DeviceOperationOutcome<string> outcome = await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct);

		// Assert
		Assert.Equal("reply-fake", outcome.Value);
	}

	// A connection test has no operation to guard, so it is judged as the connect that it is.
	[Fact]
	public async Task ProbeAsync_OfAStatelessProtocol_IsGuardedAsAConnect()
	{
		// Arrange
		await using OperationRunnerRig rig = Rig();
		RecordingGuard guard = new();
		IDeviceOperationRunner runner = RunnerOf(rig, guard);

		// Act
		DeviceProbeResult result = await runner.ProbeAsync(rig.NewRequest(), Ct);

		// Assert
		Assert.True(result.Connected);
		Assert.Equal([ConnectionAttemptResult.Connected], guard.Results);
	}

	private sealed class RecordingGuard : IConnectionGuard
	{
		private readonly List<(ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome)> _observed = [];

		public Func<ConnectionAttempt, bool>? Refuses { get; set; }

		public IReadOnlyList<ConnectionAttemptOutcome> Outcomes => [.. _observed.Select(static observed => observed.Outcome)];

		public IReadOnlyList<ConnectionAttemptResult> Results => [.. _observed.Select(static observed => observed.Outcome.Result)];

		public (ConnectionAttempt Attempt, ConnectionAttemptResult Result)[] Of(DeviceOperationKind kind) =>
			[.. _observed.Where(observed => observed.Attempt.Operation.Kind == kind).Select(static observed => (observed.Attempt, observed.Outcome.Result))];

		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) =>
			ValueTask.FromResult(Refuses?.Invoke(attempt) == true ? ConnectionGuardDecision.Deny("guard.test", ConnectionRefusal.Busy) : ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
		{
			_observed.Add((attempt, outcome));
			return ValueTask.CompletedTask;
		}
	}
}
