// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.PolicyEngine.EngineRig;
using static GoldBull.NetTiller.Governance.PolicyEngine.PolicyRules;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// Tests of the engine in a container with the client of NetTiller: the same rules decide at the preflight of the client (the commands of a request, with the context of the call) and at the write gate of the session (the exact text, for the
/// commands of a caller-defined operation that the preflight never sees); each condition of a rule applies through the real client; a request for approval reaches the approval hooks of the container; and a container without the engine behaves as it
/// did.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolicyEngineClientTests : IDisposable
{
	private const string CANARY = "canary-4711";

	private readonly List<EngineRig> _rigs = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (EngineRig rig in _rigs)
		{
			rig.Dispose();
		}
	}

	private static string PolicyRefusal(string code) => $"The request was refused by the command policy (reason code: {code}). Nothing was sent to the device.";

	private static string GateRefusal(string code) => $"The write was refused by the session write gate (reason code: {code}). None of its text was written to the device.";

	private static Task<CommandResult> Run(INetTillerClient client, DeviceTarget target, string command) => client.SendCommandAsync(target, command, cancellationToken: Ct);

	private static Task<string> ExecuteAsync(INetTillerClient client, DeviceTarget target, string command) =>
		client.ExecuteAsync(target, async (session, token) => (await session.SendCommandAsync(command, null, token)).Output, Ct);

	private EngineRig Rig(Action<IGovernanceBuilder> governance, Action<IServiceCollection>? configure = null)
	{
		EngineRig rig = new(governance, configure);
		_rigs.Add(rig);
		return rig;
	}

	private EngineRig RigWith(params IEnumerable<PolicyRule> rules) => Rig(governance => governance.AddPolicyEngine().UpdatePolicyEngine(options => options.Rules.AddRange(rules)));

	/// <summary>
	/// Verifies that a command that a rule denies is refused at the preflight with the fixed text and the code of the rule, before any device is opened, and that neither the message, nor the exception, nor the audit event of the refusal carries the command or the pattern.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_UnderADenyingRule_IsRefusedBeforeAnythingOpens_AndQuotesNothing()
	{
		// Arrange
		AuditSpy sink = new();
		using EngineRig rig = new(governance => governance.AddAuditSink(sink).AddPolicyEngine().UpdatePolicyEngine(options => options.Rules.Add(Rule(PolicyEffect.Deny, "policy.blocked", commands: [$"^uname .*{CANARY}"]))));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, Target(), $"uname {CANARY}"));
		AuditEvent denied = Assert.Single(sink.Events);

		// Assert
		Assert.Equal(PolicyRefusal("policy.blocked"), refusal.Message);
		Assert.Empty(rig.Ssh.Transports);
		Assert.Equal(AuditOutcome.Denied, denied.Outcome);
		Assert.Equal("policy.blocked", denied.ReasonCode);
		Assert.DoesNotContain(CANARY, refusal.ToString(), StringComparison.Ordinal);
		string everyText = string.Join('|', [denied.Host, denied.DeviceType, denied.Identity, denied.CredentialDomain, denied.TransportName, denied.Actor, denied.ReasonCode, denied.ToString()]);
		Assert.DoesNotContain(CANARY, everyText, StringComparison.Ordinal);
		Assert.DoesNotContain("uname", everyText, StringComparison.Ordinal);
	}

	// A read-only mode is one rule on the access. The command-line client says nothing about the access of a call, so everything that is not a known read counts as a write, on a session that a caller holds too.
	[Fact]
	public async Task AReadOnlyRule_RefusesTheWritesOfACommandLineClient_OnAHeldSessionToo()
	{
		// Arrange
		using EngineRig rig = RigWith(Rule(PolicyEffect.Deny, "policy.read-only", access: [DeviceOperationAccess.Write]));

		// Act
		DeviceUnsupportedException configured = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(Target(), ["hostname lab1"], new ConfigOptions { ErrorPattern = "^error" }, Ct));
		DeviceUnsupportedException commanded = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, Target(), "uname -r"));
		await using DeviceSessionLease lease = await rig.Provider.GetRequiredService<INetTillerDeviceClient>().OpenAsync(Target(), cancellationToken: Ct);
		DeviceUnsupportedException held = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => lease.Session.SendCommandAsync("uname -a", null, Ct));

		// Assert
		Assert.Equal(PolicyRefusal("policy.read-only"), configured.Message);
		Assert.Equal(PolicyRefusal("policy.read-only"), commanded.Message);
		Assert.Equal(GateRefusal("policy.read-only"), held.Message);
		Assert.DoesNotContain(rig.Ssh.Writes, static write => write.Contains("hostname", StringComparison.Ordinal) || write.Contains("uname", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a rule on writes refuses a configuration read with a command of the caller, which can do anything, and lets the read with the command of the platform run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AReadOnlyRule_RefusesAConfigurationReadWithACommandOfTheCaller_AndNotTheOneOfThePlatform()
	{
		// Arrange
		using EngineRig rig = RigWith(Rule(PolicyEffect.Deny, "policy.read-only", access: [DeviceOperationAccess.Write]));
		DeviceTarget target = Target(deviceType: "cisco_ios");

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.GetConfigAsync(target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "show clock" }, Ct));
		int transportsAfterRefusal = rig.Ssh.Transports.Count;
		Exception? builtIn = await Record.ExceptionAsync(() => rig.Client.GetConfigAsync(target, ConfigSource.Running, Ct));

		// Assert
		Assert.Equal(PolicyRefusal("policy.read-only"), refusal.Message);
		Assert.Equal(0, transportsAfterRefusal);
		Assert.DoesNotContain("refused", builtIn?.Message ?? string.Empty, StringComparison.Ordinal);
		Assert.Contains(rig.Ssh.Writes, static write => write.Contains("show running-config", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a command that no rule matches runs and returns its output.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThatNoRuleMatches_Runs()
	{
		// Arrange
		using EngineRig rig = new(governance => governance.AddPolicyEngine().UpdatePolicyEngine(options => options.Rules.Add(Rule(PolicyEffect.Deny, commands: ["^reload"]))));

		// Act
		CommandResult result = await Run(rig.Client, Target(), "uname -r");

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
	}

	/// <summary>
	/// Verifies that the commands of a caller-defined operation, which the preflight never sees, are judged by the same rules at the write gate: the device is opened, the denied text is never written, and the refusal says so with the code of the rule.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_UnderADenyingRule_IsRefusedByTheGate_AndTheTextIsNeverWritten()
	{
		// Arrange
		using EngineRig rig = new(governance => governance.AddPolicyEngine().UpdatePolicyEngine(options => options.Rules.Add(Rule(PolicyEffect.Deny, "policy.blocked", commands: ["^uname -a$"]))));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ExecuteAsync(rig.Client, Target(), "uname -a"));
		string allowed = await ExecuteAsync(rig.Client, Target(), "uname -r");

		// Assert
		Assert.Equal(GateRefusal("policy.blocked"), refusal.Message);
		Assert.DoesNotContain(rig.Ssh.Writes, static write => write.Contains("uname -a", StringComparison.Ordinal));
		Assert.Equal("6.8.0-generic", allowed);
		Assert.Contains(rig.Ssh.Writes, static write => write.Contains("uname -r", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the gate also judges the text of a typed call that the preflight allowed, as the last guard, with the context of the call: a rule on the actor that the preflight does not apply is applied at the gate when the roles are the same, and the
	/// two decide alike for the same request.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_TheSameRulesDecideAtThePreflightAndAtTheGate()
	{
		// Arrange
		using EngineRig rig = RigWith(Rule(PolicyEffect.Deny, "policy.no-contractors", roles: ["contractor"], commands: ["^uname"]));

		// Act
		DeviceUnsupportedException typed = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, Target(roles: ["contractor"]), "uname -r"));
		DeviceUnsupportedException executed = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ExecuteAsync(rig.Client, Target(roles: ["contractor"]), "uname -r"));
		string operatorRuns = await ExecuteAsync(rig.Client, Target(roles: ["operator"]), "uname -r");
		CommandResult typedOperatorRuns = await Run(rig.Client, Target(roles: ["operator"]), "uname -r");

		// Assert
		Assert.Equal(PolicyRefusal("policy.no-contractors"), typed.Message);
		Assert.Equal(GateRefusal("policy.no-contractors"), executed.Message);
		Assert.Equal("6.8.0-generic", operatorRuns);
		Assert.Equal("6.8.0-generic", typedOperatorRuns.Output);
	}

	/// <summary>
	/// Verifies that a rule on a role comes from the actor of the call: it applies to an actor that has the role, not to one that does not, and not to an anonymous caller.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AppliesARoleRuleToTheRolesOfTheActor()
	{
		// Arrange
		using EngineRig rig = RigWith(Rule(PolicyEffect.Deny, roles: ["contractor"], commands: ["^uname"]));

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, Target(roles: ["employee", "contractor"]), "uname -r"));
		CommandResult employee = await Run(rig.Client, Target(roles: ["employee"]), "uname -r");
		CommandResult anonymous = await Run(rig.Client, Target(), "uname -r");

		// Assert
		Assert.Equal("6.8.0-generic", employee.Output);
		Assert.Equal("6.8.0-generic", anonymous.Output);
	}

	/// <summary>
	/// Verifies that a rule on a site comes from a pattern over the host of the device: it applies to the devices of the site and not to the others.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AppliesASiteRuleToTheHostsThatMatchItsPattern()
	{
		// Arrange
		using EngineRig rig = RigWith(Rule(PolicyEffect.Deny, sites: [@"\.lon1\."], commands: ["^uname"]));

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, Target(LONDON_HOST), "uname -r"));
		CommandResult newYork = await Run(rig.Client, Target(NEW_YORK_HOST), "uname -r");

		// Assert
		Assert.Equal("6.8.0-generic", newYork.Output);
	}

	/// <summary>
	/// Verifies that a rule on an operation applies to the client member that was called and to no other.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_AppliesAnOperationRuleToTheMemberThatWasCalled()
	{
		// Arrange
		using EngineRig rig = RigWith(Rule(PolicyEffect.Deny, "policy.no-batches", operations: [DeviceOperationKind.SendCommands]));

		// Act
		DeviceUnsupportedException batch = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(Target(), ["uname -r"], cancellationToken: Ct));
		CommandResult single = await Run(rig.Client, Target(), "uname -r");

		// Assert
		Assert.Equal(PolicyRefusal("policy.no-batches"), batch.Message);
		Assert.Equal("6.8.0-generic", single.Output);
	}

	/// <summary>
	/// Verifies that a rule for a base device type applies in a domain that reaches the device over a protocol like SSH and in a domain that reaches it over a protocol like Telnet alike, and that a name with a protocol suffix matches nothing in either.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AppliesABaseDeviceTypeRuleInEveryDomainAlike_AndASuffixedNameMatchesNothing()
	{
		// Arrange
		using EngineRig byBase = RigWith(Rule(PolicyEffect.Deny, deviceTypes: ["cisco_ios"], commands: ["^show clock"]));
		using EngineRig bySuffix = RigWith(Rule(PolicyEffect.Deny, deviceTypes: ["cisco_ios_ssh", "cisco_ios_telnet"], commands: ["^show clock"]));
		DeviceTarget cisco = Target(deviceType: "cisco_ios");

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(byBase.Client, cisco, "show clock"));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(byBase.LabClient, cisco, "show clock"));
		CommandResult overSsh = await Run(bySuffix.Client, cisco, "show clock");
		CommandResult overTelnet = await Run(bySuffix.LabClient, cisco, "show clock");

		// Assert
		Assert.Empty(byBase.Ssh.Transports);
		Assert.Empty(byBase.Telnet.Transports);
		Assert.Contains("12:00:00", overSsh.Output, StringComparison.Ordinal);
		Assert.Contains("12:00:00", overTelnet.Output, StringComparison.Ordinal);
		Assert.Single(bySuffix.Ssh.Transports);
		Assert.Single(bySuffix.Telnet.Transports);
	}

	/// <summary>
	/// Verifies that a request that a rule sends for approval reaches the approval hook of the container, which reads the code of the rule and confirms it, that the command runs when the hook approves it, and that the engine, as the write gate, lets the approved command through.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThatARuleSendsForApproval_ReachesTheHook_AndRunsWhenTheHookAllows()
	{
		// Arrange
		ApprovalSpy hook = new() { Confirm = true };
		using EngineRig rig = Rig(governance => governance.AddApprovalHook(hook).AddPolicyEngine().UpdatePolicyEngine(options => options.Rules.Add(Rule(PolicyEffect.RequireApproval, "policy.change-window", commands: ["^uname -a"]))));

		// Act
		CommandResult approved = await Run(rig.Client, Target(), "uname -a");
		CommandResult plain = await Run(rig.Client, Target(), "uname -r");

		// Assert
		Assert.Equal("Linux lab 6.8.0-generic x86_64", approved.Output);
		Assert.Equal("6.8.0-generic", plain.Output);
		Assert.Equal(["policy.change-window", null], hook.Codes);
	}

	/// <summary>
	/// Verifies that a request that a rule sends for approval and the hook refuses is refused with the code of the hook, and that nothing is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThatARuleSendsForApproval_IsRefusedWhenTheHookRefuses()
	{
		// Arrange
		ApprovalSpy hook = new() { Decision = ApprovalDecision.Deny("change-window.closed") };
		using EngineRig rig = Rig(governance => governance.AddApprovalHook(hook).AddPolicyEngine().UpdatePolicyEngine(options => options.Rules.Add(Rule(PolicyEffect.RequireApproval, commands: ["^uname -a"]))));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, Target(), "uname -a"));

		// Assert
		Assert.Equal("The operation was refused by the approval hook (reason code: change-window.closed). Nothing was sent to the device.", refusal.Message);
		Assert.Empty(rig.Ssh.Transports);
	}

	/// <summary>
	/// Verifies that a request that a rule sends for approval is refused when the container has no approval hook to ask, so that the requirement is never taken for an allowance.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThatARuleSendsForApproval_IsRefusedWhenNoHookExists()
	{
		// Arrange
		using EngineRig rig = RigWith(Rule(PolicyEffect.RequireApproval, commands: ["^uname -a"]));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, Target(), "uname -a"));

		// Assert
		Assert.Equal("The request needs an approval and no approval hook is registered (reason code: policy.approval-unavailable). Nothing was sent to the device.", refusal.Message);
		Assert.Empty(rig.Ssh.Transports);
	}

	/// <summary>
	/// Verifies that the commands of a caller-defined operation that a rule sends for approval are refused at the write gate even when the hook would confirm every code, because the hook was asked about the operation and never about the text, and the refusal has the code <c>policy.approval-not-granted</c>, which does not read as a request that is still pending. A caller-defined operation is the stand-in for a step of a product: a step runs its commands through the same session.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_WithATextThatARuleSendsForApproval_IsRefusedByTheGate_EvenWhenTheHookAllows()
	{
		// Arrange
		ApprovalSpy hook = new() { Confirm = true };
		using EngineRig rig = Rig(governance => governance.AddApprovalHook(hook).AddPolicyEngine().UpdatePolicyEngine(options => options.Rules.Add(Rule(PolicyEffect.RequireApproval, commands: ["^uname -a"]))));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ExecuteAsync(rig.Client, Target(), "uname -a"));
		string plain = await ExecuteAsync(rig.Client, Target(), "uname -r");

		// Assert
		Assert.Equal(GateRefusal("policy.approval-not-granted"), refusal.Message);
		Assert.DoesNotContain(rig.Ssh.Writes, static write => write.Contains("uname -a", StringComparison.Ordinal));
		Assert.Equal("6.8.0-generic", plain);
		Assert.Equal([null, null], hook.Codes);
	}

	/// <summary>
	/// Verifies that a container that never used the package behaves as it did: the reference policy of the core denies, nothing of the package is registered, and a client with no governance sends everything.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AContainerWithoutTheEngine_BehavesAsBefore_WithTheReferencePolicyAsTheFallback()
	{
		// Arrange
		using EngineRig reference = Rig(static governance => governance.AddCommandPolicy(static options => options.DenyPatterns.Add("^uname -a")));
		using EngineRig bare = Rig(static _ => { });

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(reference.Client, Target(), "uname -a"));
		CommandResult allowed = await Run(reference.Client, Target(), "uname -r");
		CommandResult everything = await Run(bare.Client, Target(), "uname -a");

		// Assert
		Assert.Equal(PolicyRefusal("policy.denied"), refusal.Message);
		Assert.Equal("6.8.0-generic", allowed.Output);
		Assert.Equal("Linux lab 6.8.0-generic x86_64", everything.Output);
		Assert.Single(reference.Provider.GetServices<ICommandPolicy>());
		Assert.Empty(reference.Provider.GetServices<ISessionWriteGate>());
		Assert.Empty(bare.Provider.GetServices<ICommandPolicy>());
		Assert.DoesNotContain(reference.Provider.GetServices<ICommandPolicy>(), static policy => policy is PolicyEngineCommandPolicy);
	}

	/// <summary>
	/// Verifies that the engine and the reference policy of the core work together, in registration order, and that a denial by either refuses the request.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheEngine_WorksTogetherWithTheReferencePolicyOfTheCore()
	{
		// Arrange
		using EngineRig rig = Rig(static governance => governance
			.AddCommandPolicy(static options => options.DenyPatterns.Add("^hostname"))
			.AddPolicyEngine()
			.UpdatePolicyEngine(static options => options.Rules.Add(Rule(PolicyEffect.Deny, "policy.blocked-a", commands: ["^uname -a"]))));

		// Act
		DeviceUnsupportedException byCore = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, Target(), "hostname"));
		DeviceUnsupportedException byEngine = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, Target(), "uname -a"));
		CommandResult allowed = await Run(rig.Client, Target(), "uname -r");

		// Assert
		Assert.Equal(PolicyRefusal("policy.denied"), byCore.Message);
		Assert.Equal(PolicyRefusal("policy.blocked-a"), byEngine.Message);
		Assert.Equal("6.8.0-generic", allowed.Output);
	}

	/// <summary>
	/// Verifies that rules that fail the validation fail the use of the client with the fixed message of the validation and never the pattern.
	/// </summary>
	[Fact]
	public void ResolvingTheClient_WithAPatternThatIsNotValid_FailsWithTheMessageOfTheValidationAndNotThePattern()
	{
		// Arrange
		using EngineRig rig = RigWith(Rule(PolicyEffect.Deny, commands: [$"(?={CANARY})x"]));

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => rig.Provider.GetServices<ICommandPolicy>().ToList());

		// Assert
		Assert.Equal("Rules[0].Commands[0] uses a construct that the linear-time regular expression engine cannot run (a lookaround, a back reference, an atomic group or a conditional).", Assert.Single(failure.Failures));
		Assert.DoesNotContain(CANARY, failure.ToString(), StringComparison.Ordinal);
	}
}
