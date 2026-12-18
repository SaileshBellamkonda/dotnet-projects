// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental endpoint model

using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Tests of <see cref="EndpointLeaseOpener"/> with the connection guards and the connect retry: what a guard is asked about an endpoint, what a refusal stops, and which failures are repeated. They also pin that a command-line attempt carries no protocol, so the
/// keys that the guards judge it by did not change.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The leases and the rig are disposed by the tests; a lease that must not exist is never made.")]
public sealed class EndpointLeaseOpenerGuardTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a guard is asked about the attempt of an endpoint with its purpose, its protocol, the fingerprint of its credentials and the operation of the open, and that it is told how the attempt ended.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithAGuard_AsksAboutTheEndpointAttempt()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new() { ServiceKey = "core-routers" };
		RecordingGuard guard = new();
		rig.Guards.Add(guard);
		DeviceEndpointRequest request = rig.Echo.Request();
		DeviceEndpointRequest acting = request with { Target = request.Target with { Actor = new OperationActor("alice") } };

		// Act
		await using DeviceEndpointLease lease = await rig.OpenAsync(acting);

		// Assert
		ConnectionAttempt attempt = Assert.Single(guard.Attempts);
		Assert.Equal(ConnectionPurpose.Endpoint, attempt.Purpose);
		Assert.Equal("echo", attempt.Protocol);
		Assert.Equal(1, attempt.Number);
		Assert.Equal(1, attempt.MaxAttempts);
		Assert.Equal(CredentialFingerprints.Of(new DeviceCredentials { Token = LoopbackEchoEndpoint.TOKEN }), attempt.CredentialFingerprint);
		PolicyContext operation = attempt.Operation;
		Assert.Equal(DeviceOperationKind.Open, operation.Kind);
		Assert.Equal("echo", operation.Protocol);
		Assert.Equal("echo", operation.TransportName);
		Assert.Equal("h.example.com", operation.Host);
		Assert.Equal(7, operation.Port);
		Assert.Equal("linux", operation.DeviceType);
		Assert.Equal("h.example.com:7", operation.Identity);
		Assert.Equal("core-routers", operation.CredentialDomain);
		Assert.Equal("alice", operation.Actor?.Id);
		Assert.Equal(ConnectionAttemptResult.Connected, Assert.Single(guard.Outcomes).Result);
	}

	/// <summary>
	/// Verifies that a password that opens a command-line session and an endpoint has one fingerprint, the key file of the options included, so a lockout guard counts them together.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithTheCredentialsOfACommandLineSession_HasTheSameFingerprint()
	{
		// Arrange
		RecordingGuard guard = new();
		using ClientRig client = new(static options => options.PrivateKeyPath = "/keys/id_fake", connectionGuards: [guard]);
		await client.Client.TestConnectionAsync(ClientRig.Target, Ct);
		await using EndpointLeaseOpenerRig rig = new();
		rig.Guards.Add(guard);
		rig.Options.Username = client.Options.Username;
		rig.Options.Password = client.Options.Password;
		rig.Options.PrivateKeyPath = client.Options.PrivateKeyPath;
		DeviceEndpointDescriptor carried = new()
		{
			Key = "echo",
			DefaultPort = 830,
			Carrier = EndpointCarrier.Channel,
			CarrierService = "echo",
			AcceptedSecrets = TransportSecretKinds.Password | TransportSecretKinds.PrivateKey,
		};

		// Act
		await using DeviceEndpointLease lease = await rig.OpenAsync(rig.Echo.Request(descriptor: carried) with { Target = new DeviceTarget("h.example.com") });

		// Assert
		Assert.Equal(2, guard.Attempts.Count);
		Assert.Equal(guard.Attempts[0].CredentialFingerprint, guard.Attempts[1].CredentialFingerprint);
	}

	/// <summary>
	/// Verifies that a guard that refuses stops the open before the delegate is called, and that the slot is given back.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WhenAGuardRefuses_NeverCallsTheDelegate()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Guards.Add(new RecordingGuard { Refuse = true });

		// Act
		DeviceBusyException refusal = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.OpenAsync());

		// Assert
		Assert.Contains("guard.test", refusal.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Echo.Connects);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that the connect retry repeats a transient failure, asking the guard about each attempt, and keeps one slot for all of them.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_AfterTransientFailures_ConnectsAgain()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new() { Retry = TestConnectRetryPolicy.Immediate(3) };
		RecordingGuard guard = new();
		rig.Guards.Add(guard);
		rig.Echo.FailNext(new DeviceConnectTimeoutException("timed out"), times: 2);

		// Act
		await using DeviceEndpointLease lease = await rig.OpenAsync();

		// Assert
		Assert.Equal(3, rig.Echo.Connects.Count);
		Assert.Equal([1, 2, 3], guard.Attempts.Select(static attempt => attempt.Number));
		Assert.All(guard.Attempts, static attempt => Assert.Equal(3, attempt.MaxAttempts));
		Assert.Single(rig.Leases.Requests);
		Assert.Equal(0, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that an authentication failure and a rejected host key are never repeated.
	/// </summary>
	/// <param name="failure">The failure of the connect.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("authentication")]
	[InlineData("host-key")]
	public async Task OpenAsync_AfterAFailureThatIsNotTransient_DoesNotRepeat(string failure)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new() { Retry = TestConnectRetryPolicy.Immediate(3) };
		rig.Echo.FailNext(failure == "authentication" ? new DeviceAuthenticationException("refused") : new DeviceHostKeyException("rejected"));

		// Act
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => rig.OpenAsync());

		// Assert
		Assert.Single(rig.Echo.Connects);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that an attempt of a command-line session over SSH and over Telnet names no protocol, so a guard judges it by the identity, the fingerprint, the domain and the site as it did before endpoints existed.
	/// </summary>
	/// <param name="protocol">The session protocol.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("ssh")]
	[InlineData("telnet")]
	public async Task SendCommandAsync_OverASessionProtocol_NamesNoProtocolInTheAttempt(string protocol)
	{
		// Arrange: the guard refuses, so the attempt is all that happens.
		RecordingGuard guard = new() { Refuse = true };
		using ClientRig rig = new(static options => options.DeviceType = "cisco_ios", connectionGuards: [guard], transport: protocol == "ssh" ? TransportDescriptor.ForSshLike() : TransportDescriptor.ForTelnetLike());

		// Act
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));

		// Assert
		ConnectionAttempt attempt = Assert.Single(guard.Attempts);
		Assert.Null(attempt.Protocol);
		Assert.Null(attempt.Operation.Protocol);
		Assert.Equal(ConnectionPurpose.Session, attempt.Purpose);
		Assert.Equal(protocol, attempt.Operation.TransportName);
	}

	private sealed class RecordingGuard : IConnectionGuard
	{
		internal List<ConnectionAttempt> Attempts { get; } = [];

		internal List<ConnectionAttemptOutcome> Outcomes { get; } = [];

		internal bool Refuse { get; init; }

		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
		{
			Attempts.Add(attempt);
			return ValueTask.FromResult(Refuse ? ConnectionGuardDecision.Deny("guard.test") : ConnectionGuardDecision.Allow());
		}

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
		{
			Outcomes.Add(outcome);
			return ValueTask.CompletedTask;
		}
	}
}
