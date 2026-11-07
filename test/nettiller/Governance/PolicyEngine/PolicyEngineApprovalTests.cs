// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.PolicyEngine.EngineRig;
using static GoldBull.NetTiller.Governance.PolicyEngine.PolicyRules;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// Tests of the approval that a rule asks for, through the real client: a hook that allows without confirming the code approves nothing, the paths on which an approval is always refused (a session that was opened, a caller-defined operation that stands for a step
/// of a product, an upload), an approval that never reaches another call, a request whose commands need approval under different codes, and a list of what is allowed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolicyEngineApprovalTests
{
	private const string UNCONFIRMED_TEXT = "The request needs an approval that no approval hook confirmed (reason code: policy.approval-unconfirmed). Nothing was sent to the device.";

	private static readonly byte[] _archive = Encoding.ASCII.GetBytes("archive bytes");

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string PolicyRefusal(string code) => $"The request was refused by the command policy (reason code: {code}). Nothing was sent to the device.";

	private static string GateRefusal(string code) => $"The write was refused by the session write gate (reason code: {code}). None of its text was written to the device.";

	private static Task<CommandResult> Run(INetTillerClient client, string command) => client.SendCommandAsync(Target(), command, cancellationToken: Ct);

	private static Task<string> ExecuteAsync(INetTillerClient client, string command) =>
		client.ExecuteAsync(Target(), async (session, token) => (await session.SendCommandAsync(command, null, token)).Output, Ct);

	private static EngineRig Rig(ApprovalSpy? hook, params IEnumerable<PolicyRule> rules) => new(governance =>
	{
		if (hook is not null)
		{
			_ = governance.AddApprovalHook(hook);
		}

		_ = governance.AddPolicyEngine().UpdatePolicyEngine(options => options.Rules.AddRange(rules));
	});

	/// <summary>
	/// Verifies that an allow-all hook, one that allows without confirming the code of the rule, does not approve the request: it is refused with the fixed text and the code <c>policy.approval-unconfirmed</c>, the audit records it as denied with that code, and nothing is
	/// opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThatARuleSendsForApproval_IsRefusedWhenTheHookAllowsWithoutConfirmingTheCode()
	{
		// Arrange
		ApprovalSpy hook = new();
		AuditSpy sink = new();
		using EngineRig rig = new(governance => governance.AddApprovalHook(hook).AddAuditSink(sink).AddPolicyEngine().UpdatePolicyEngine(options => options.Rules.Add(Rule(PolicyEffect.RequireApproval, "policy.change-window", commands: ["^uname -a"]))));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "uname -a"));
		AuditEvent denied = Assert.Single(sink.Events);

		// Assert
		Assert.Equal(UNCONFIRMED_TEXT, refusal.Message);
		Assert.Equal(["policy.change-window"], hook.Codes);
		Assert.Equal(AuditOutcome.Denied, denied.Outcome);
		Assert.Equal("policy.approval-unconfirmed", denied.ReasonCode);
		Assert.Empty(rig.Ssh.Transports);
	}

	/// <summary>
	/// Verifies that a write of a session that a caller opened by hand is refused at the gate when a rule sends it for approval, even when the hook confirms every code it is shown: the hook was asked about the opening of the session and never about the text. The
	/// refusal has the code <c>policy.approval-not-granted</c>, the text is never written, and a command that no rule matches still runs on the session.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_ASessionWriteThatARuleSendsForApproval_IsRefusedByTheGate_EvenWhenTheHookConfirmsEveryCode()
	{
		// Arrange
		ApprovalSpy hook = new() { Confirm = true };
		using EngineRig rig = Rig(hook, Rule(PolicyEffect.RequireApproval, "policy.change-window", commands: ["^uname -a"]));
		INetTillerDeviceClient devices = rig.Provider.GetRequiredService<INetTillerDeviceClient>();

		// Act
		await using DeviceSessionLease lease = await devices.OpenAsync(Target(), cancellationToken: Ct);
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => lease.Session.SendCommandAsync("uname -a", null, Ct));
		CommandResult plain = await lease.Session.SendCommandAsync("uname -r", null, Ct);

		// Assert
		Assert.Equal(GateRefusal("policy.approval-not-granted"), refusal.Message);
		Assert.DoesNotContain(rig.Ssh.Writes, static write => write.Contains("uname -a", StringComparison.Ordinal));
		Assert.Equal("6.8.0-generic", plain.Output);
		Assert.Equal([null], hook.Codes);
	}

	/// <summary>
	/// Verifies that an upload that a rule sends for approval is refused at the gate, before the approval hooks are asked and before anything is opened, in a container with a hook and in a container without one, with the code <c>policy.approval-not-granted</c>.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_AnUploadThatARuleSendsForApproval_IsRefusedByTheGate_BeforeAnyHookIsAsked()
	{
		// Arrange
		ApprovalSpy hook = new() { Confirm = true };
		PolicyRule rule = Rule(PolicyEffect.RequireApproval, "policy.change-window", operations: [DeviceOperationKind.TransferFile]);
		using EngineRig withHook = Rig(hook, rule);
		using EngineRig withoutHook = Rig(hook: null, rule);
		FileTransferRequest upload = new() { Direction = FileTransferDirection.Put, RemotePath = "/var/tmp/backup.tgz", Content = _archive };

		// Act
		DeviceUnsupportedException first = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => withHook.Client.TransferFileAsync(Target(), upload, Ct));
		DeviceUnsupportedException second = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => withoutHook.Client.TransferFileAsync(Target(), upload, Ct));

		// Assert
		Assert.Equal(GateRefusal("policy.approval-not-granted"), first.Message);
		Assert.Equal(GateRefusal("policy.approval-not-granted"), second.Message);
		Assert.Empty(hook.Codes);
		Assert.Empty(withHook.Ssh.Transports);
		Assert.Empty(withoutHook.Ssh.Transports);
	}

	/// <summary>
	/// Verifies that an approval does not leak to a later call on the same client: a command that a rule sends for approval runs once it was confirmed, and the same text in a caller-defined operation, which stands for a step of a product, on the same client is
	/// refused by the gate, and never written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThenExecuteAsync_OnTheSameClient_NeverCarriesTheApprovalOver()
	{
		// Arrange
		ApprovalSpy hook = new() { Confirm = true };
		using EngineRig rig = Rig(hook, Rule(PolicyEffect.RequireApproval, "policy.change-window", commands: ["^uname -a"]));

		// Act
		CommandResult approved = await Run(rig.Client, "uname -a");
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ExecuteAsync(rig.Client, "uname -a"));

		// Assert
		Assert.Equal("Linux lab 6.8.0-generic x86_64", approved.Output);
		Assert.Equal(GateRefusal("policy.approval-not-granted"), refusal.Message);
		Assert.Single(rig.Ssh.Writes, static write => write.Contains("uname -a", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the approval of one call never reaches a call that runs meanwhile: while the first call waits in its hook, the same text in a caller-defined operation on the same client is refused by the gate, and the first call runs once it is released.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhileAnotherCallRuns_TheApprovalOfOneCallIsNeverSeenByTheOther()
	{
		// Arrange
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ApprovalSpy hook = new()
		{
			Confirm = true,
			Before = async (context, token) =>
			{
				if (context.Kind == DeviceOperationKind.SendCommand)
				{
					_ = entered.TrySetResult();
					await release.Task.WaitAsync(token).ConfigureAwait(false);
				}
			},
		};
		using EngineRig rig = Rig(hook, Rule(PolicyEffect.RequireApproval, "policy.change-window", commands: ["^uname -a"]));

		// Act
		Task<CommandResult> first = Run(rig.Client, "uname -a");
		await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ExecuteAsync(rig.Client, "uname -a"));
		bool firstWaited = !first.IsCompleted;
		_ = release.TrySetResult();
		CommandResult approved = await first;

		// Assert
		Assert.True(firstWaited);
		Assert.Equal(GateRefusal("policy.approval-not-granted"), refusal.Message);
		Assert.Equal("Linux lab 6.8.0-generic x86_64", approved.Output);
		Assert.Single(rig.Ssh.Writes, static write => write.Contains("uname -a", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a batch whose commands need approval under different codes is refused at the preflight with the code <c>policy.approval-mixed</c>, before the hook is asked and before anything is opened or run, and that a batch that needs approval under one code
	/// runs when the hook confirms it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_WhoseCommandsNeedApprovalUnderDifferentCodes_IsRefusedBeforeAnythingRuns()
	{
		// Arrange
		ApprovalSpy hook = new() { Confirm = true };
		using EngineRig rig = Rig(hook, Rule(PolicyEffect.RequireApproval, "policy.window-a", commands: ["^uname -r"]), Rule(PolicyEffect.RequireApproval, "policy.window-b", commands: ["^uname -a"]));

		// Act
		DeviceUnsupportedException mixed = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(Target(), ["uname -r", "uname -a"], cancellationToken: Ct));
		IReadOnlyList<CommandResult> same = await rig.Client.SendCommandsAsync(Target(), ["uname -r", "uname -r"], cancellationToken: Ct);

		// Assert
		Assert.Equal(PolicyRefusal("policy.approval-mixed"), mixed.Message);
		Assert.Equal(["policy.window-a"], hook.Codes);
		Assert.Equal(2, same.Count);
	}

	/// <summary>
	/// Verifies, through the client, a list of what is allowed: with the default effect of a denial a command that an allowing rule matches runs, any other command is refused at the preflight with the code <c>policy.denied</c> and in a caller-defined operation by the gate,
	/// and the text that the gate is asked about and no rule allows (here the first command of a caller-defined operation) is refused too.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AListOfWhatIsAllowed_AllowsOnlyWhatARuleAllows_AtThePreflightAndAtTheGate()
	{
		// Arrange
		using EngineRig rig = new(governance => governance.AddPolicyEngine().UpdatePolicyEngine(options =>
		{
			options.DefaultEffect = PolicyEffect.Deny;
			options.Rules.Add(Rule(PolicyEffect.Allow, commands: ["^uname -r$"]));
		}));

		// Act
		CommandResult allowed = await Run(rig.Client, "uname -r");
		DeviceUnsupportedException typed = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "hostname"));
		string executed = await ExecuteAsync(rig.Client, "uname -r");
		DeviceUnsupportedException gated = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ExecuteAsync(rig.Client, "hostname"));

		// Assert
		Assert.Equal("6.8.0-generic", allowed.Output);
		Assert.Equal(PolicyRefusal("policy.denied"), typed.Message);
		Assert.Equal("6.8.0-generic", executed);
		Assert.Equal(GateRefusal("policy.denied"), gated.Message);
		Assert.DoesNotContain(rig.Ssh.Writes, static write => write.Contains("hostname", StringComparison.Ordinal));
	}
}
