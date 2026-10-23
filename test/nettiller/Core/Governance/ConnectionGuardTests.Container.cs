// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <content>The guards as the container carries them: every client that the container builds, for every credential domain, gives the registered guards to the connects it makes.</content>
public sealed partial class ConnectionGuardTests
{
	private const string OWNER = "GoldBull.NetTiller.Core.Tests";

	private readonly ManualTimeProvider _time = new();

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = TestSessions.PASSWORD;
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}

	private ScriptedTransportFactory NewTransports() => new(TestProtocols.SSH, _time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };

	/// <summary>
	/// Verifies that the guards that the container holds reach the client that the container builds (not only the one a test builds by hand): with two guards registered by the verb, both are asked in registration order, the second
	/// refuses, and no transport is created.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AClientFromTheContainer_GivesTheRegisteredGuardsToItsConnects()
	{
		// Arrange
		EventLog events = new();
		FirstGuard first = new(new RecordingGuard("first", events));
		SecondGuard second = new(new RecordingGuard("second", events) { OnEvaluate = (_, _) => ValueTask.FromResult(ConnectionGuardDecision.Deny("second.denied")) });
		ScriptedTransportFactory transports = NewTransports();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services
			.AddNetTillerWithDefaultDrivers(Domain)
			.UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), transports)
			.ConfigureGovernance(governance => governance.AddConnectionGuard(first).AddConnectionGuard(second));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DeviceBusyException refusal = await Assert.ThrowsAsync<DeviceBusyException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains("reason code: second.denied", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(["first:evaluate", "second:evaluate", "first:observe:NotAttempted"], events.Events);
		Assert.Empty(transports.Requests);
	}

	/// <summary>
	/// Verifies that one guard serves every credential domain of the container: a guard registered from the builder of one domain is asked about the connects of the other too, sees the domain of each, and sees equal fingerprints
	/// for the same credentials.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AGuardOfTheContainer_ServesEveryCredentialDomain_AndSeesTheDomainOfEachConnect()
	{
		// Arrange
		RecordingGuard guard = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), NewTransports());
		_ = services
			.AddNetTiller(Domain, "lab")
			.UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), NewTransports())
			.ConfigureGovernance(governance => governance.AddConnectionGuard(guard));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal([null, "lab"], guard.Attempts.Select(static attempt => attempt.Operation.CredentialDomain));
		Assert.Equal(guard.Attempts[0].CredentialFingerprint, guard.Attempts[1].CredentialFingerprint);
	}

	/// <summary>
	/// Verifies that a container with no guard connects as it always did.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AClientFromAContainerWithNoGuard_Connects()
	{
		// Arrange
		ScriptedTransportFactory transports = NewTransports();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), transports);
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.Single(transports.Requests);
	}

	// Two types, because a guard is registered once by type: two instances of one type are one guard.
	private sealed class FirstGuard(RecordingGuard inner) : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => inner.EvaluateAsync(attempt, cancellationToken);

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => inner.ObserveAsync(attempt, outcome);
	}

	private sealed class SecondGuard(RecordingGuard inner) : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => inner.EvaluateAsync(attempt, cancellationToken);

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => inner.ObserveAsync(attempt, outcome);
	}
}
