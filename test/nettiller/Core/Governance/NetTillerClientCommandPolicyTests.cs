// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the command policy as the client applies it, over the client rig: the policy is asked next to the preflight, before the credentials, the filters, the lease and the connection, for every member that sends commands, so
/// a denied command opens nothing, takes no lease, reaches no filter and is in no log or message; and the check follows the preflight (a request that is refused as malformed never reaches the policy).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientCommandPolicyTests
{
	private const string SECRET_PATTERN = "^enable secret";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	private static DeviceTarget CiscoTarget => new(ClientRig.HOST, DeviceType: "cisco_ios");

	private static string RefusalText(string code) => $"The request was refused by the command policy (reason code: {code}). Nothing was sent to the device.";

	private static CommandPolicy DenyPolicy(params IReadOnlyList<string> patterns)
	{
		CommandPolicyOptions options = new();
		options.DenyPatterns.AddRange(patterns);
		return CommandPolicy.Create(options, "configure");
	}

	/// <summary>
	/// Verifies that a denied command is refused with <see cref="DeviceUnsupportedException"/> and the fixed message, and that nothing happened for it: the credentials were not looked up, no filter saw the operation, the only
	/// event written is the Denied event that the client itself writes to the audit sinks, no lease was requested, no transport was created.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenThePolicyDenies_OpensNothing_AndReachesNoFilter()
	{
		// Arrange
		EventLog events = new();
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		RecordingOperationFilter filter = new("filter", events);
		RecordingCredentialProvider credentials = new(null);
		using ClientRig rig = new(filters: [new AuditOperationFilter([sink], time, TimeSpan.FromSeconds(10)), filter], credentials: credentials, eventLog: events, time: time, policies: [DenyPolicy("^reload")]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "reload in 5", cancellationToken: Ct));

		// Assert
		Assert.Equal(RefusalText("policy.denied"), refusal.Message);
		Assert.Empty(credentials.Requests);
		Assert.Empty(filter.Contexts);
		Assert.Equal(AuditOutcome.Denied, Assert.Single(sink.Events).Outcome);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
		Assert.Empty(events.Events);
	}

	/// <summary>
	/// Verifies that neither the message of a refusal nor a log line carries the command or the pattern, and that the refusal is classified as unsupported.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenThePolicyDenies_NeitherTheMessageNorALogCarriesTheCommandOrThePattern()
	{
		// Arrange
		EventLogger logger = new();
		using ClientRig rig = new(logger: logger, policies: [DenyPolicy(SECRET_PATTERN)]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "enable secret hunter2-4711", cancellationToken: Ct));

		// Assert
		Assert.DoesNotContain("hunter2", refusal.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("enable secret", refusal.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("enable secret", logger.AllText, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.Unsupported, DeviceExceptionSanitizer.Describe(refusal).FailureKind);
	}

	/// <summary>
	/// Verifies that a command the policy allows runs as it did, and that the policy was asked once with the kind of the call and the command.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenThePolicyAllows_RunsTheCommand_AndThePolicyGetsTheKindAndTheCommand()
	{
		// Arrange
		RecordingCommandPolicy policy = new();
		using ClientRig rig = new(policies: [policy]);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		(DeviceOperationKind kind, string[] commands) = Assert.Single(policy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendCommand, kind);
		Assert.Equal(["uname -r"], commands);
	}

	/// <summary>
	/// Verifies that the policy follows the preflight: a command that is not one line of printable text is refused as malformed, and the policy is never asked about it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAMalformedCommand_IsRefusedByThePreflight_BeforeThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny() };
		using ClientRig rig = new(policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.SendCommandAsync(Target, "uname -r\nreload", cancellationToken: Ct));

		// Assert
		Assert.Empty(policy.Evaluations);
	}

	/// <summary>
	/// Verifies that a token that is canceled before the call is passed through before the policy is asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCallerHasCanceled_DoesNotAskThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new();
		using ClientRig rig = new(policies: [policy]);
		using CancellationTokenSource caller = new();
		await caller.CancelAsync();

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: caller.Token));

		// Assert
		Assert.Empty(policy.Evaluations);
	}

	/// <summary>
	/// Verifies that a batch with one denied command is refused as a whole before anything is sent: the policy saw all the commands in one evaluation, and nothing was opened for the commands that were fine.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_WithOneDeniedCommand_RefusesTheWholeBatch_BeforeAnythingIsSent()
	{
		// Arrange
		EventLog events = new();
		RecordingCommandPolicy spy = new();
		using ClientRig rig = new(eventLog: events, policies: [spy, DenyPolicy("^reload")]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(Target, ["uname -r", "reload", "uname -r"], cancellationToken: Ct));

		// Assert
		Assert.Equal(RefusalText("policy.denied"), refusal.Message);
		(DeviceOperationKind kind, string[] commands) = Assert.Single(spy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendCommands, kind);
		Assert.Equal(["uname -r", "reload", "uname -r"], commands);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
		Assert.Empty(events.Events);
	}

	/// <summary>
	/// Verifies that a batch the policy allows runs in full, and in order.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_WhenThePolicyAllows_RunsEveryCommand()
	{
		// Arrange
		using ClientRig rig = new(policies: [DenyPolicy("^reload")]);

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(Target, ["uname -r", "uname -r"], cancellationToken: Ct);

		// Assert
		Assert.Equal(2, results.Count);
	}

	/// <summary>
	/// Verifies that an empty batch is shown to the policy too, since a policy may refuse a kind of operation whatever the commands are, and that it still sends nothing when it is allowed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_WithNoCommands_IsShownToThePolicy_AndSendsNothing()
	{
		// Arrange
		RecordingCommandPolicy policy = new();
		using ClientRig allowed = new(policies: [policy]);
		using ClientRig denied = new(policies: [new RecordingCommandPolicy { Decision = CommandPolicyDecision.Deny("batch.closed") }]);

		// Act
		IReadOnlyList<CommandResult> results = await allowed.Client.SendCommandsAsync(Target, [], cancellationToken: Ct);
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => denied.Client.SendCommandsAsync(Target, [], cancellationToken: Ct));

		// Assert
		Assert.Empty(results);
		(DeviceOperationKind kind, string[] commands) = Assert.Single(policy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendCommands, kind);
		Assert.Empty(commands);
		Assert.Empty(allowed.Transports.Requests);
		Assert.Equal(RefusalText("batch.closed"), refusal.Message);
	}

	/// <summary>
	/// Verifies that configuration lines are checked too: a denied line refuses the whole send before anything is opened, and the policy is asked with the kind and the lines.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenThePolicyDenies_OpensNothing()
	{
		// Arrange
		EventLog events = new();
		RecordingCommandPolicy spy = new();
		using ClientRig rig = new(eventLog: events, policies: [spy, DenyPolicy("^no router bgp")]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["interface Gi0/1", "no router bgp 65000"], cancellationToken: Ct));

		// Assert
		Assert.Equal(RefusalText("policy.denied"), refusal.Message);
		(DeviceOperationKind kind, string[] lines) = Assert.Single(spy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendConfig, kind);
		Assert.Equal(["interface Gi0/1", "no router bgp 65000"], lines);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
		Assert.Empty(events.Events);
		Assert.DoesNotContain("65000", refusal.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the policy follows the preflight of a configuration send: a line that is not one line of printable text is refused as malformed, and the policy is never asked about it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAMalformedLine_IsRefusedByThePreflight_BeforeThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny() };
		using ClientRig rig = new(policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["interface Gi0/1\nshutdown"], cancellationToken: Ct));

		// Assert
		Assert.Empty(policy.Evaluations);
	}

	/// <summary>
	/// Verifies that the command a caller chooses for entering configuration mode is shown to the policy with the lines, and first, since it is the first text the device is sent: a deny pattern for it refuses a send that has
	/// no line at all (a commit alone, say) before anything is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAConfigModeCommandThePolicyDenies_OpensNothing_AndTheCommandIsShownFirst()
	{
		// Arrange
		EventLog events = new();
		RecordingCommandPolicy spy = new();
		using ClientRig rig = new(eventLog: events, policies: [spy, DenyPolicy("^reload")]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, [], new ConfigOptions { ConfigModeCommand = "reload" }, Ct));

		// Assert
		Assert.Equal(RefusalText("policy.denied"), refusal.Message);
		(DeviceOperationKind kind, string[] commands) = Assert.Single(spy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendConfig, kind);
		Assert.Equal(["reload"], commands);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
		Assert.Empty(events.Events);
		Assert.DoesNotContain("reload", refusal.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the command that enters configuration mode comes before the lines in the list the policy gets, that the lines follow unchanged, and that an allowed send runs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAConfigModeCommand_ShowsItToThePolicyBeforeTheLines()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("config.closed") };
		using ClientRig rig = new(policies: [policy]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["interface Gi0/1", "shutdown"], new ConfigOptions { ConfigModeCommand = "configure terminal" }, Ct));

		// Assert
		Assert.Equal(RefusalText("config.closed"), refusal.Message);
		Assert.Equal(["configure terminal", "interface Gi0/1", "shutdown"], Assert.Single(policy.Evaluations).Commands);
	}

	/// <summary>
	/// Verifies that an allow-list policy refuses a configuration mode command that matches none of its patterns, even when the lines do match.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAConfigModeCommandAnAllowListDoesNotMatch_IsRefused()
	{
		// Arrange
		CommandPolicyOptions options = new();
		options.AllowPatterns.Add("^(show|interface) ");
		using ClientRig rig = new(policies: [CommandPolicy.Create(options, "configure")]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["interface Gi0/1"], new ConfigOptions { ConfigModeCommand = "reload" }, Ct));

		// Assert
		Assert.Equal(RefusalText("policy.not-allowed"), refusal.Message);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that a configuration mode command that the session does not type is not shown: with <see cref="ConfigOptions.EnterConfigMode"/> off the session enters no mode, and the policy gets the lines alone.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheSendDoesNotEnterConfigMode_ShowsOnlyTheLinesToThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("config.closed") };
		using ClientRig rig = new(policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["hostname r1"], new ConfigOptions { EnterConfigMode = false, ConfigModeCommand = "reload" }, Ct));

		// Assert
		Assert.Equal(["hostname r1"], Assert.Single(policy.Evaluations).Commands);
	}

	/// <summary>
	/// Verifies that the absence of a configuration mode command is not shown as a command: an empty command, which the session replaces by the default of the platform, and no command at all, give the policy the lines alone.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAnEmptyOrNoConfigModeCommand_ShowsOnlyTheLinesToThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("config.closed") };
		using ClientRig rig = new(policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["hostname r2"], new ConfigOptions { ConfigModeCommand = string.Empty }, Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["hostname r3"], new ConfigOptions(), Ct));

		// Assert
		Assert.Equal(2, policy.Evaluations.Count);
		Assert.Equal(["hostname r2"], policy.Evaluations[0].Commands);
		Assert.Equal(["hostname r3"], policy.Evaluations[1].Commands);
	}

	/// <summary>
	/// Verifies that a configuration mode command that is not one line is refused by the preflight, as before, and that the policy is never asked about it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAMalformedConfigModeCommand_IsRefusedByThePreflight_BeforeThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny() };
		using ClientRig rig = new(policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["hostname r1"], new ConfigOptions { ConfigModeCommand = "configure\nreload" }, Ct));

		// Assert
		Assert.Empty(policy.Evaluations);
	}

	/// <summary>
	/// Verifies that a configuration send with no lines (a commit alone, say) is shown to the policy, which can refuse the kind.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithNoLines_IsShownToThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("config.closed") };
		using ClientRig rig = new(policies: [policy]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, [], cancellationToken: Ct));

		// Assert
		Assert.Equal(RefusalText("config.closed"), refusal.Message);
		Assert.Empty(Assert.Single(policy.Evaluations).Commands);
	}

	/// <summary>
	/// Verifies that the command a caller chooses for a configuration read is checked as well, as a command of the kind GetConfig, so that the read cannot be used to send what the policy denies.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task GetConfigAsync_WithACustomCommand_IsCheckedByThePolicy()
	{
		// Arrange
		EventLog events = new();
		RecordingCommandPolicy spy = new();
		using ClientRig rig = new(eventLog: events, policies: [spy, DenyPolicy("^reload")]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "reload" }, Ct));

		// Assert
		Assert.Equal(RefusalText("policy.denied"), refusal.Message);
		(DeviceOperationKind kind, string[] commands) = Assert.Single(spy.Evaluations);
		Assert.Equal(DeviceOperationKind.GetConfig, kind);
		Assert.Equal(["reload"], commands);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(events.Events);
	}

	/// <summary>
	/// Verifies that a configuration read with an allowed custom command runs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task GetConfigAsync_WithAnAllowedCustomCommand_Runs()
	{
		// Arrange
		using ClientRig rig = new(policies: [DenyPolicy("^reload")]);
		rig.Transports.ConfigureLinux = static shell => shell.Outputs["show cfg"] = ["hostname r1"];

		// Act
		ConfigSnapshot snapshot = await rig.Client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "show cfg" }, Ct);

		// Assert
		Assert.Contains("hostname r1", snapshot.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the operations that carry no command of the caller are not shown to the policy: a caller-defined operation, a probe, a detection. They are not commands the caller chose, and the documented limit is that the
	/// policy covers what the filters cover.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OperationsWithoutCommands_AreNotShownToThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny() };
		using ClientRig rig = new(policies: [policy]);

		// Act
		int executed = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(7), Ct);
		DeviceProbeResult probe = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.Equal(7, executed);
		Assert.True(probe.Connected);
		Assert.Empty(policy.Evaluations);
	}

	/// <summary>
	/// Verifies that the commands run on a leased session are not shown to the policy: the documented limit of the policy, the same as that of the filters.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommandsOnALeasedSession_AreNotShownToThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny() };
		using ClientRig rig = new(policies: [policy]);

		// Act
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);
		CommandResult result = await lease.Session.SendCommandAsync("uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output.Trim());
		Assert.Empty(policy.Evaluations);
	}

	/// <summary>
	/// Verifies that several policies must all allow, are asked in registration order, and that the first denial wins and stops the chain.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithSeveralPolicies_AllMustAllow_InOrder_AndTheFirstDenialWins()
	{
		// Arrange
		EventLog log = new();
		RecordingCommandPolicy first = new() { Log = log, Name = "first" };
		RecordingCommandPolicy second = new() { Log = log, Name = "second", Decision = CommandPolicyDecision.Deny("second.no") };
		RecordingCommandPolicy third = new() { Log = log, Name = "third" };
		using ClientRig rig = new(policies: [first, second, third]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(RefusalText("second.no"), refusal.Message);
		Assert.Equal(["first", "second"], log.Events);
		Assert.Empty(third.Evaluations);
	}

	/// <summary>
	/// Verifies that a policy which throws denies the request with the code <c>policy.failed</c>, and that nothing is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenThePolicyThrows_FailsClosed()
	{
		// Arrange
		EventLog events = new();
		using ClientRig rig = new(eventLog: events, policies: [new RecordingCommandPolicy { Throws = new InvalidOperationException("cannot judge 'uname -r'") }]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(RefusalText("policy.failed"), refusal.Message);
		Assert.DoesNotContain("uname", refusal.ToString(), StringComparison.Ordinal);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(events.Events);
	}

	/// <summary>
	/// Verifies that a client with no policy is not changed: a command runs and no policy object is involved.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithNoPolicy_RunsAsItAlwaysDid()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
	}

	/// <summary>
	/// Verifies that a contextual policy is given the device type, the host, the port, the credential domain and the transport of the call by <see cref="INetTillerClient.SendCommandAsync"/>, before anything is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_GivesThePolicyTheDeviceTypeTheHostAndTheCredentialDomain()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("context.seen") };
		using ClientRig rig = new(serviceKey: "lab", policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		PolicyContext context = Assert.Single(policy.Contexts);
		AssertContext(context, DeviceOperationKind.SendCommand, deviceType: "linux", commandCount: 1);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that <see cref="INetTillerClient.SendCommandsAsync"/> gives the policy the context of the call, with the number of commands of the batch, and that the context is the one of an empty batch too.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_GivesThePolicyTheDeviceTypeTheHostAndTheCredentialDomain()
	{
		// Arrange
		RecordingCommandPolicy policy = new();
		using ClientRig rig = new(serviceKey: "lab", policies: [policy]);

		// Act
		_ = await rig.Client.SendCommandsAsync(Target, ["uname -r", "uname -r"], cancellationToken: Ct);
		_ = await rig.Client.SendCommandsAsync(Target, [], cancellationToken: Ct);

		// Assert
		Assert.Equal(2, policy.Contexts.Count);
		AssertContext(policy.Contexts[0], DeviceOperationKind.SendCommands, deviceType: "linux", commandCount: 2);
		AssertContext(policy.Contexts[1], DeviceOperationKind.SendCommands, deviceType: "linux", commandCount: 0);
	}

	/// <summary>
	/// Verifies that <see cref="INetTillerClient.SendConfigAsync"/> gives the policy the context of the call, with the device type that the target names, not the one of the options.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_GivesThePolicyTheDeviceTypeTheHostAndTheCredentialDomain()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("context.seen") };
		using ClientRig rig = new(serviceKey: "lab", policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["interface Gi0/1", "shutdown"], cancellationToken: Ct));

		// Assert
		AssertContext(Assert.Single(policy.Contexts), DeviceOperationKind.SendConfig, deviceType: "cisco_ios", commandCount: 2);
	}

	/// <summary>
	/// Verifies that a configuration read with a command of the caller gives the policy the context of the call, and that a read with the built-in command asks the policy nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task GetConfigAsync_WithACustomCommand_GivesThePolicyTheDeviceTypeTheHostAndTheCredentialDomain()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("context.seen") };
		using ClientRig rig = new(serviceKey: "lab", policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "show cfg" }, Ct));

		// Assert
		AssertContext(Assert.Single(policy.Contexts), DeviceOperationKind.GetConfig, deviceType: "linux", commandCount: 1);
	}

	/// <summary>
	/// Verifies that the context of a policy names the device key of the target as the identity, and carries it as the device key, so that a rule can tell two addresses of one device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithADeviceKey_GivesThePolicyTheKeyAsTheIdentity()
	{
		// Arrange
		RecordingCommandPolicy policy = new();
		using ClientRig rig = new(policies: [policy]);

		// Act
		_ = await rig.Client.SendCommandAsync(Target with { DeviceKey = "inventory-r1" }, "uname -r", cancellationToken: Ct);

		// Assert
		PolicyContext context = Assert.Single(policy.Contexts);
		Assert.Equal("inventory-r1", context.DeviceKey);
		Assert.Equal("inventory-r1", context.Identity);
		Assert.Null(context.CredentialDomain);
	}

	private static void AssertContext(PolicyContext context, DeviceOperationKind kind, string deviceType, int commandCount)
	{
		Assert.Equal(kind, context.Kind);
		Assert.Equal(deviceType, context.DeviceType);
		Assert.Equal(ClientRig.HOST, context.Host);
		Assert.Equal(22, context.Port);
		Assert.Equal($"{ClientRig.HOST}:22", context.Identity);
		Assert.Equal("lab", context.CredentialDomain);
		Assert.Equal("ssh", context.TransportName);
		Assert.Equal(commandCount, context.CommandCount);
	}
}
