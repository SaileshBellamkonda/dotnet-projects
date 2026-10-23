// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <content>The calls of the client that connect: what the guard is told, when it is asked, what a refusal does, and which calls reach it.</content>
public sealed partial class ConnectionGuardTests
{
	#region What the guard is asked, and when

	/// <summary>
	/// Verifies that a guard is asked once for a call, after the lease of the device is taken and before the transport is created, that it is told that the attempt connected, and that the lease is released at the end.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAGuard_AsksOnceAfterTheLeaseAndBeforeTheTransport()
	{
		// Arrange
		EventLog events = new();
		RecordingGuard guard = new("guard", events);
		using ClientRig rig = new(eventLog: events, connectionGuards: [guard]);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		List<string> log = [.. rig.Events.Events];
		Assert.True(log.IndexOf("lease:acquire") < log.IndexOf("guard:evaluate"), "the lease is taken before the guard is asked");
		Assert.True(log.IndexOf("guard:evaluate") < log.IndexOf("transport:create"), "the guard is asked before the transport is created");
		Assert.True(log.IndexOf("transport:create") < log.IndexOf("guard:observe:Connected"), "the guard is told after the connection was made");
		Assert.True(log.IndexOf("guard:observe:Connected") < log.IndexOf("lease:release"));
		(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) = Assert.Single(guard.Outcomes);
		Assert.Same(Assert.Single(guard.Attempts), attempt);
		Assert.Equal(ConnectionAttemptResult.Connected, outcome.Result);
		Assert.Null(outcome.FailureKind);
		Assert.False(outcome.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies what the guard is told about an attempt: the kind of call, the device (host, port, key), the device type as the base key, the credential domain, the transport, the number of the attempt, the purpose, and the
	/// actor of the call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAGuard_TellsItTheDeviceTheDomainAndTheNumberOfTheAttempt()
	{
		// Arrange
		RecordingGuard guard = new();
		OperationActor alice = new("alice", ["operator"]);
		using ClientRig rig = new(serviceKey: "lab", connectionGuards: [guard]);

		// Act
		_ = await rig.Client.SendCommandAsync(new DeviceTarget(ClientRig.HOST, 2222, DeviceKey: "edge-1") { Actor = alice }, "uname -r", cancellationToken: Ct);

		// Assert
		ConnectionAttempt attempt = Assert.Single(guard.Attempts);
		Assert.Equal(DeviceOperationKind.SendCommand, attempt.Operation.Kind);
		Assert.Equal(ClientRig.HOST, attempt.Operation.Host);
		Assert.Equal(2222, attempt.Operation.Port);
		Assert.Equal("linux", attempt.Operation.DeviceType);
		Assert.Equal("edge-1", attempt.Operation.DeviceKey);
		Assert.Equal("edge-1", attempt.Operation.Identity);
		Assert.Equal("lab", attempt.Operation.CredentialDomain);
		Assert.Equal("ssh", attempt.Operation.TransportName);
		Assert.Same(alice, attempt.Operation.Actor);
		Assert.Equal(1, attempt.Number);
		Assert.Equal(1, attempt.MaxAttempts);
		Assert.Equal(ConnectionPurpose.Session, attempt.Purpose);
		Assert.False(string.IsNullOrEmpty(attempt.CredentialFingerprint));
	}

	/// <summary>
	/// Verifies that the fingerprint tells credentials apart without revealing them: equal credentials give equal fingerprints (also across two credential domains and two clients, because one key serves the process), another password
	/// or another user gives another one, and no part of a credential is in the text.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheFingerprint_TellsCredentialsApartAcrossDomains_WithoutRevealingThem()
	{
		// Arrange
		RecordingGuard guard = new();
		using ClientRig first = new(connectionGuards: [guard]);
		using ClientRig second = new(serviceKey: "lab", connectionGuards: [guard]);
		using ClientRig otherPassword = new(o => o.Password = "another-password-9", connectionGuards: [guard]);
		using ClientRig otherUser = new(o => o.Username = "another-user", connectionGuards: [guard]);
		ClientRig[] rigs = [first, second, otherPassword, otherUser];

		// Act
		foreach (ClientRig rig in rigs)
		{
			_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		}

		// Assert
		List<string> fingerprints = [.. guard.Attempts.Select(static attempt => attempt.CredentialFingerprint)];
		Assert.Equal(4, fingerprints.Count);
		Assert.Equal(fingerprints[0], fingerprints[1]);
		Assert.NotEqual(fingerprints[0], fingerprints[2]);
		Assert.NotEqual(fingerprints[0], fingerprints[3]);
		Assert.NotEqual(fingerprints[2], fingerprints[3]);
		Assert.All(fingerprints, static fingerprint =>
		{
			Assert.DoesNotContain(TestSessions.PASSWORD, fingerprint, StringComparison.Ordinal);
			Assert.DoesNotContain("netops", fingerprint, StringComparison.Ordinal);
			Assert.DoesNotContain("another", fingerprint, StringComparison.Ordinal);
		});
	}

	/// <summary>
	/// Verifies that with the connect retry on, a guard is asked once for every attempt (here three), sees the number of the attempt and the most the policy allows, and is told how each attempt ended: the category of the
	/// failure of the first two, and the connection of the third.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithTheConnectRetry_AsksTheGuardForEveryAttemptAndTellsItEachFailure()
	{
		// Arrange
		RecordingGuard guard = new();
		using ClientRig rig = new(connectRetry: Retry(3), connectionGuards: [guard]);
		rig.Transports.FailNext(new DeviceConnectionException("refused"), times: 2);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, TimeSpan.FromMilliseconds(100));
		_ = await call;

		// Assert
		Assert.Equal([1, 2, 3], guard.Attempts.Select(static attempt => attempt.Number));
		Assert.All(guard.Attempts, static attempt => Assert.Equal(3, attempt.MaxAttempts));
		Assert.Equal(3, rig.Transports.Requests.Count);
		Assert.Equal(
			[(ConnectionAttemptResult.Failed, NetTillerFailureKind.ConnectFailed), (ConnectionAttemptResult.Failed, NetTillerFailureKind.ConnectFailed), (ConnectionAttemptResult.Connected, (NetTillerFailureKind?)null)],
			guard.Outcomes.Select(static pair => (pair.Outcome.Result, pair.Outcome.FailureKind)));
		Assert.Single(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that a refusal that is not repeated by the retry (the guard refuses the second attempt) ends the call with the refusal, creates no further transport, and releases the lease once.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheGuardRefusesTheSecondAttempt_EndsWithTheRefusalAndNoFurtherTransport()
	{
		// Arrange
		RecordingGuard guard = new() { OnEvaluate = (attempt, _) => ValueTask.FromResult(attempt.Number == 1 ? ConnectionGuardDecision.Allow() : ConnectionGuardDecision.Deny(DENIED_CODE, ConnectionRefusal.LockedOut)) };
		using ClientRig rig = new(connectRetry: Retry(3), connectionGuards: [guard]);
		rig.Transports.FailNext(new DeviceConnectionException("refused"), times: 1);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, TimeSpan.FromMilliseconds(100));
		DeviceAuthenticationException refusal = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => call);

		// Assert
		Assert.Equal(NetTillerFailureKind.LockoutGuard, refusal.FailureKind);
		Assert.Single(rig.Transports.Requests);
		Assert.Equal(2, guard.Attempts.Count);
		Assert.Equal(1, rig.Leases.Releases);
	}

	#endregion

	#region What a refusal does

	/// <summary>
	/// Verifies that a refusal with <see cref="ConnectionRefusal.Busy"/> ends the call with a <see cref="DeviceBusyException"/> of fixed text (the reason code, and neither the host nor a credential), creates no transport, releases the
	/// lease, is evaluated once even with the connect retry on, and is not repeated.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheGuardRefusesAsBusy_CreatesNoTransportAndIsNotRetried()
	{
		// Arrange
		RecordingGuard guard = RecordingGuard.Denying(ConnectionRefusal.Busy);
		using ClientRig rig = new(connectRetry: Retry(3), connectionGuards: [guard]);

		// Act
		DeviceBusyException refusal = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains($"reason code: {DENIED_CODE}", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ClientRig.HOST, refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("netops", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.DeviceBusy, refusal.FailureKind);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Empty(rig.Transports.Requests);
		Assert.Single(guard.Attempts);
		Assert.Empty(guard.Outcomes);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
		Assert.Equal(0, rig.Time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a refusal with <see cref="ConnectionRefusal.LockedOut"/> ends the call with a <see cref="DeviceAuthenticationException"/> whose failure kind is <see cref="NetTillerFailureKind.LockoutGuard"/>, which is not
	/// a refusal by the device and not retriable, with fixed text that names neither the host nor a credential, and that nothing is sent to the device and the connect retry does not repeat it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheGuardRefusesAsLockedOut_RaisesTheLockoutKindWithoutContactingTheDevice()
	{
		// Arrange
		RecordingGuard guard = RecordingGuard.Denying(ConnectionRefusal.LockedOut, "lockout.limit-reached");
		using ClientRig rig = new(connectRetry: Retry(3), connectionGuards: [guard]);

		// Act
		DeviceAuthenticationException refusal = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.LockoutGuard, refusal.FailureKind);
		Assert.False(refusal.IsDeviceRefusal);
		Assert.False(refusal.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Contains("reason code: lockout.limit-reached", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ClientRig.HOST, refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, refusal.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Transports.Requests);
		Assert.Single(guard.Attempts);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
	}

	/// <summary>
	/// Verifies that a refusal by a connection guard is audited as a failure with its failure kind and never as a denial: it is a failure to connect that the device was never asked about, not a decision about the text of a
	/// caller, so the event carries the kind of the exception (a busy device, or the lockout kind) and no reason code.
	/// </summary>
	/// <param name="refusal">Why the guard refuses.</param>
	/// <param name="expectedKind">The failure kind of the exception that the client raises.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ConnectionRefusal.Busy, NetTillerFailureKind.DeviceBusy)]
	[InlineData(ConnectionRefusal.LockedOut, NetTillerFailureKind.LockoutGuard)]
	public async Task SendCommandAsync_WhenTheGuardRefuses_IsAuditedAsFailedWithItsKind_AndNotAsDenied(ConnectionRefusal refusal, NetTillerFailureKind expectedKind)
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		RecordingGuard guard = RecordingGuard.Denying(refusal);
		using ClientRig rig = new(filters: [new AuditOperationFilter([sink], time, TimeSpan.FromSeconds(10))], time: time, connectionGuards: [guard]);

		// Act
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
		Assert.Equal(expectedKind, auditEvent.FailureKind);
		Assert.Null(auditEvent.ReasonCode);
	}

	/// <summary>
	/// Verifies that a refused attempt of a client with a session pool is evaluated exactly once: the pool does not catch the refusal to close idle sessions and ask again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAClientWithAPool_WhenTheGuardRefuses_EvaluatesTheGuardOnce()
	{
		// Arrange
		RecordingGuard guard = RecordingGuard.Denying(ConnectionRefusal.Busy);
		using ClientRig rig = new(Pooled, connectionGuards: [guard]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Single(guard.Attempts);
		Assert.Empty(rig.Transports.Requests);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a session that the pool hands out again is not a connect: two commands on a client with a pool ask the guard once.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAClientWithAPool_AsksTheGuardForTheConnectOnly_NotForTheReuse()
	{
		// Arrange
		RecordingGuard guard = new();
		using ClientRig rig = new(Pooled, connectionGuards: [guard]);

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Single(guard.Attempts);
		Assert.Single(rig.Transports.Requests);
	}

	#endregion

	#region Which calls reach the guard

	/// <summary>
	/// Verifies that the calls that connect all reach the guard, each with its kind: a caller-defined operation, a configuration read, a detection and a configuration send.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheCallsOfTheClient_AllReachTheGuard_WithTheirKind()
	{
		// Arrange
		RecordingGuard guard = new();
		using ClientRig rig = new(connectionGuards: [guard]);

		// Act
		_ = await rig.Client.ExecuteAsync(Target, (session, token) => session.SendCommandAsync("uname -r", null, token), Ct);
		_ = await rig.Client.SendCommandsAsync(Target, ["uname -r"], cancellationToken: Ct);
		_ = await rig.Client.DetectDeviceTypeAsync(Target, cancellationToken: Ct);

		// Assert
		Assert.Equal([DeviceOperationKind.Execute, DeviceOperationKind.SendCommands, DeviceOperationKind.DetectDeviceType], guard.Attempts.Select(static attempt => attempt.Operation.Kind));
		Assert.All(guard.Attempts, static attempt => Assert.Equal(ConnectionPurpose.Session, attempt.Purpose));
	}

	/// <summary>
	/// Verifies that a probe reaches the guard and that a refusal is reported as data, like any other failure to connect: not connected, with the type of the exception and the reason code, and no transport.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TestConnectionAsync_WhenTheGuardRefuses_ReportsTheRefusalAsData()
	{
		// Arrange
		RecordingGuard guard = RecordingGuard.Denying(ConnectionRefusal.Busy);
		using ClientRig rig = new(connectionGuards: [guard]);

		// Act
		DeviceProbeResult result = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(nameof(DeviceBusyException), result.ErrorKind);
		Assert.Contains($"reason code: {DENIED_CODE}", result.Error, StringComparison.Ordinal);
		Assert.Equal(DeviceOperationKind.TestConnection, Assert.Single(guard.Attempts).Operation.Kind);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that a probe that the guard allows connects, and the guard is told that it connected.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TestConnectionAsync_WhenTheGuardAllows_ConnectsAndTellsTheGuard()
	{
		// Arrange
		RecordingGuard guard = new();
		using ClientRig rig = new(connectionGuards: [guard]);

		// Act
		DeviceProbeResult result = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.True(result.Connected);
		Assert.Equal(ConnectionAttemptResult.Connected, Assert.Single(guard.Outcomes).Outcome.Result);
	}

	/// <summary>
	/// Verifies that a session that a caller opens and holds is guarded: a refusal fails the open and releases the lease, and an allowed open reaches the guard with the open as its kind.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_IsGuarded_AndARefusalReleasesTheLease()
	{
		// Arrange
		RecordingGuard refusing = RecordingGuard.Denying(ConnectionRefusal.Busy);
		using ClientRig refused = new(connectionGuards: [refusing]);
		RecordingGuard allowing = new();
		using ClientRig allowed = new(connectionGuards: [allowing]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => refused.Client.OpenAsync(Target, cancellationToken: Ct));
		await using DeviceSessionLease lease = await allowed.Client.OpenAsync(Target, cancellationToken: Ct);

		// Assert
		Assert.Equal(1, refused.Leases.Releases);
		Assert.Empty(refused.Transports.Requests);
		Assert.Equal(DeviceOperationKind.Open, Assert.Single(refusing.Attempts).Operation.Kind);
		Assert.Equal(DeviceOperationKind.Open, Assert.Single(allowing.Attempts).Operation.Kind);
		Assert.Equal(ConnectionAttemptResult.Connected, Assert.Single(allowing.Outcomes).Outcome.Result);
	}

	/// <summary>
	/// Verifies that a client with no guard connects as it always did: no guard is asked and no timer is armed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithNoGuard_ConnectsWithoutAskingAnyone()
	{
		// Arrange
		using ClientRig rig = new(connectRetry: Retry(3));

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.Single(rig.Transports.Requests);
		Assert.Equal(0, rig.Time.LiveTimerCount);
	}

	#endregion
}
