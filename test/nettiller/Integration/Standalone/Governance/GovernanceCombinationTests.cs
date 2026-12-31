// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The governance projects combined in one container, over real SSH to an in-process scripted device: the policy engine asks for an approval that the callback adapter answers, and a policy denial is recorded by the
/// hash-chained audit sink in a file that the chain verifier then walks. The projects reference only the core and never each other, so the only place where they meet is a host that registers them together; this project is
/// that host because it references the core, the four governance projects and the resilience guards, and neither the workflow engine nor the Durable Task product.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GovernanceCombinationTests
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	private const string APPROVAL_CODE = "approve.show";

	private const string DENIAL_CODE = "deny.reload";

	private const string SECRET_TOKEN = "nt-audit-secret-token-7";

	private static readonly DeviceScenario _scenario = DeviceScenarios.For("cisco_ios");

	private static void Register(IServiceCollection services, Action<IGovernanceBuilder> governance, Action<PolicyEngineOptions> rules)
	{
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = services.AddNetTiller(configure: null).ConfigureGovernance(builder =>
		{
			_ = builder.AddPolicyEngine().UpdatePolicyEngine(rules);
			governance(builder);
		});
	}

	private static ScriptedClient Client(ScriptedSshServer server, Action<IServiceCollection> configureServices) =>
		ScriptedClient.Create(server, _scenario.DeviceType, options => options.PrivilegedModeSecret = _scenario.PrivilegedModeSecret, configureServices);

	private static string Describe(string record)
	{
		using JsonDocument document = JsonDocument.Parse(record);
		JsonElement root = document.RootElement;
		return $"{root.GetProperty("outcome").GetString()}|{root.GetProperty("reasonCode").GetString()}";
	}

	private static void RequireApprovalForTheShowCommand(PolicyEngineOptions options)
	{
		PolicyRule rule = new() { Effect = PolicyEffect.RequireApproval, ReasonCode = APPROVAL_CODE };
		rule.Commands.Add($"^{Regex.Escape(_scenario.ShowCommand)}$");
		options.Rules.Add(rule);
	}

	private static void DenyReload(PolicyEngineOptions options)
	{
		PolicyRule rule = new() { Effect = PolicyEffect.Deny, ReasonCode = DENIAL_CODE };
		rule.Commands.Add("^reload\\b");
		options.Rules.Add(rule);
	}

	#region Require approval answered by the callback adapter

	/// <summary>
	/// Verifies the whole path of an approval: the policy engine answers "require approval" for the show command under a reason code, the operation filter asks the callback adapter, the callback sees that code in the
	/// context and confirms it, and the command then runs and returns the output of the device (the write gate of the engine honours the approval the filter noted). The callback is asked once, for that one operation.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PolicyEngineRequireApproval_WhenTheCallbackConfirmsTheCode_RunsTheCommand()
	{
		// Arrange
		List<string> asked = [];
		await using ScriptedSshServer server = await _scenario.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		using ScriptedClient host = Client(
			server,
			configureServices: services => Register(
				services,
				governance => governance.AddCallbackApproval((context, _) =>
				{
					asked.Add($"{context.Kind}|{string.Join(',', context.ApprovalReasonCodes)}");
					return ValueTask.FromResult<ApprovalDecision?>(ApprovalDecision.Approve(context.ApprovalReasonCodes));
				}),
				RequireApprovalForTheShowCommand));
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult result = await host.Client.SendCommandAsync(host.Target, _scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		Assert.Contains(_scenario.ShowExpected, result.Output, StringComparison.Ordinal);
		Assert.Equal(["SendCommand|approve.show"], asked);
	}

	/// <summary>
	/// Verifies the other answer of the callback: a callback that refuses the asked code stops the operation before anything is sent, with the refusal of the approval hook, and the device never sees the command.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PolicyEngineRequireApproval_WhenTheCallbackRefuses_RefusesTheOperationBeforeTheDeviceIsReached()
	{
		// Arrange
		await using ScriptedSshServer server = await _scenario.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		using ScriptedClient host = Client(
			server,
			configureServices: services => Register(
				services,
				governance => governance.AddCallbackApproval(static (_, _) => ValueTask.FromResult<ApprovalDecision?>(ApprovalDecision.Deny("approval.refused"))),
				RequireApprovalForTheShowCommand));
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => host.Client.SendCommandAsync(host.Target, _scenario.ShowCommand, cancellationToken: limit.Token));

		// Assert
		Assert.Equal("The operation was refused by the approval hook (reason code: approval.refused). Nothing was sent to the device.", refused.Message);
		Assert.Equal(0, server.AcceptedSessions);
	}

	/// <summary>
	/// Verifies the control of the two rows above: the same policy with no callback registered is refused, because an approval that no hook answers is not an approval, so it is the callback adapter that lets the
	/// command through in the first row.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PolicyEngineRequireApproval_WithoutACallback_IsRefused()
	{
		// Arrange
		await using ScriptedSshServer server = await _scenario.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		using ScriptedClient host = Client(
			server,
			configureServices: services => Register(services, static _ => { }, RequireApprovalForTheShowCommand));
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => host.Client.SendCommandAsync(host.Target, _scenario.ShowCommand, cancellationToken: limit.Token));

		// Assert
		Assert.Equal(0, server.AcceptedSessions);
		Assert.Equal("The request needs an approval and no approval hook is registered (reason code: policy.approval-unavailable). Nothing was sent to the device.", refused.Message);
	}

	#endregion

	#region Denial recorded by the hash-chained sink

	/// <summary>
	/// Verifies that a command the policy engine denies leaves a record in the hash-chained audit file: the file is read back while the sink still holds it and walked by the chain verifier, it is a valid chain of the
	/// records of the two operations (an allowed command and the denied one), the denied one carries the outcome and the reason code of the rule, and no record holds the text of the denied command.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PolicyEngineDenial_IsRecordedByTheHashChainedSink_AsAChainThatVerifies()
	{
		// Arrange
		using LabTempDirectory directory = new();
		string auditPath = Path.Combine(directory.Path, "audit.chain");
		await using ScriptedSshServer server = await _scenario.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		using ScriptedClient host = Client(
			server,
			configureServices: services => Register(
				services,
				governance => governance.AddHashChainedAudit(() => new FileStream(auditPath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite)),
				DenyReload));
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult allowed = await host.Client.SendCommandAsync(host.Target, _scenario.ShowCommand, cancellationToken: limit.Token);
		DeviceUnsupportedException denied = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => host.Client.SendCommandAsync(host.Target, $"reload {SECRET_TOKEN}", cancellationToken: limit.Token));
		// The sink still holds the file for writing, so the reader has to share that access, which Windows enforces.
		await using FileStream audit = new(auditPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		using StreamReader reader = new(audit);
		string[] records = (await reader.ReadToEndAsync(limit.Token)).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		await using FileStream chain = new(auditPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		AuditChainVerification verification = await AuditChainVerifier.VerifyAsync(chain, limit.Token);

		// Assert
		Assert.Contains(_scenario.ShowExpected, allowed.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_TOKEN, denied.Message, StringComparison.Ordinal);
		Assert.True(verification.IsValid, verification.Message);
		Assert.Equal(2, records.Length);
		Assert.Equal(2, verification.Head.Count);
		Assert.Equal(["Succeeded|", "Denied|deny.reload"], records.Select(static record => Describe(record)));
		Assert.DoesNotContain(records, static record => record.Contains(SECRET_TOKEN, StringComparison.Ordinal));
	}

	#endregion
}
