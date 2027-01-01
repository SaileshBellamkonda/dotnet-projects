// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.GovernedChanges;

/// <summary>Entry point of the governance sample: command policy, approval, write gate, dry run and audit.</summary>
[SuppressMessage("Globalization", "CA1303:Do not pass literals as localized parameters", Justification = "A console sample prints English text.")]
internal static class Program
{
	private const string HOST = "edge-1.example.com";

	private const string APPROVER_ROLE = "network-lead";

	private static readonly DeviceTarget _target = new(HOST, Name: "edge-1");

	private static readonly ConfigOptions _commit = new() { CommitAfter = true };

	private static async Task<int> Main()
	{
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(1));
		DirectoryInfo directory = Directory.CreateTempSubdirectory("nettiller-governance-");
		try
		{
			string auditPath = Path.Combine(directory.FullName, "audit.ndjson");
			bool passed = await RunAsync(auditPath, limit.Token).ConfigureAwait(false);

			// 7. The audit file is read after the provider is disposed, so that every record is in it.
			passed &= await VerifyAuditAsync(auditPath, limit.Token).ConfigureAwait(false);

			Console.WriteLine(passed ? "All steps behaved as expected." : "A step did not behave as expected.");
			return passed ? 0 : 1;
		}
		catch (NetTillerException exception)
		{
			await Console.Error.WriteLineAsync($"{exception.GetType().Name}: {exception.Message}").ConfigureAwait(false);
			return 1;
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	private static async Task<bool> RunAsync(string auditPath, CancellationToken cancellationToken = default)
	{
		ServiceCollection services = new();

		// The governance packages bind their options from configuration, so the container needs one, even an empty one.
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());

		// The in-memory device waits on a clock that the replay advances, so the container needs this clock.
		_ = services.AddSingleton<TimeProvider>(new ManualTimeProvider());
		_ = services
			.AddNetTiller(static options => options.DeviceType = LabDriver.DEVICE_TYPE)
			.ConfigureDrivers(static drivers => drivers.Add(
				"NetTiller.GovernedChanges",
				new DriverDefinition("Lab", LabDriver.Describe(), static platform => new LabDriver(platform))))
			.UseFakeDeviceProtocol()
			.ConfigureGovernance(governance => governance
				.AddPolicyEngine()
				.UpdatePolicyEngine(static options =>
				{
					options.Rules.Add(new PolicyRule { Effect = PolicyEffect.Deny, ReasonCode = "change.logging", Commands = { "^no logging" } });
					options.Rules.Add(new PolicyRule { Effect = PolicyEffect.RequireApproval, ReasonCode = "change.time-source", Commands = { "^ntp server " } });
				})
				.AddCallbackApproval(ApproveAsync)
				.AddHashChainedAudit(() => new FileStream(auditPath, FileMode.Append, FileAccess.Write, FileShare.Read)));

		ServiceProvider provider = services.BuildServiceProvider();
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(false);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For(HOST);

		bool passed = true;
		using (ActorScope.Begin(new OperationActor("operator@example.com", ["operator"])))
		{
			Console.WriteLine("1. An allowed read.");
			CommandResult read = await client.SendCommandAsync(_target, "show clock", cancellationToken: cancellationToken).ConfigureAwait(false);
			passed &= Expect(!read.Failed, "show clock was sent");

			Console.WriteLine("2. The command policy refuses to remove logging.");
			passed &= await RefusedAsync(token => client.SendConfigAsync(_target, ["no logging host 192.0.2.10"], _commit, token), cancellationToken).ConfigureAwait(false);

			Console.WriteLine("3. A change of the time source needs approval; an operator does not get it.");
			passed &= await RefusedAsync(token => client.SendConfigAsync(_target, ["ntp server 192.0.2.20"], _commit, token), cancellationToken).ConfigureAwait(false);
			passed &= Expect(device.Running.Count == 0, "the device is unchanged");
		}

		using (ActorScope.Begin(new OperationActor("lead@example.com", [APPROVER_ROLE])))
		{
			Console.WriteLine("4. A dry run of the change plans it and writes nothing.");
			ConfigResult plan = await client.SendConfigAsync(_target, ["ntp server 192.0.2.20"], _commit with { DryRun = true }, cancellationToken).ConfigureAwait(false);
			Console.WriteLine($"   planned: {string.Join(" | ", plan.PlannedLines ?? [])}");
			passed &= Expect(plan.IsDryRun && device.Running.Count == 0 && device.Commits == 0, "the device is unchanged");

			Console.WriteLine("5. The network lead approves the real change.");
			ConfigResult change = await client.SendConfigAsync(_target, ["ntp server 192.0.2.20"], _commit, cancellationToken).ConfigureAwait(false);
			Console.WriteLine($"   running configuration: {string.Join(" | ", device.Running)}");
			passed &= Expect(change.Committed && device.Running.Contains("ntp server 192.0.2.20"), "the change was committed");

			Console.WriteLine("6. The write gate judges what a held session writes, too.");
			DeviceSessionLease lease = await provider.GetRequiredService<INetTillerDeviceClient>().OpenAsync(_target, cancellationToken: cancellationToken).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable release = lease.ConfigureAwait(false);
			passed &= await RefusedAsync(token => lease.Session.SendConfigAsync(["no logging host 192.0.2.10"], _commit, token), cancellationToken).ConfigureAwait(false);
			passed &= Expect(device.Running.Count == 1, "the device still holds one line");
		}

		return passed;
	}

	// The approval system of the sample: the reason codes that the policy asks about are approved for a network lead only.
	private static ValueTask<ApprovalDecision?> ApproveAsync(DeviceOperationContext context, CancellationToken cancellationToken)
	{
		if (context.ApprovalReasonCodes.Count == 0)
		{
			return ValueTask.FromResult<ApprovalDecision?>(ApprovalDecision.Allow());
		}

		bool approved = context.Actor?.Roles.Contains(APPROVER_ROLE, StringComparer.Ordinal) == true;
		return ValueTask.FromResult<ApprovalDecision?>(approved
			? ApprovalDecision.Approve(context.ApprovalReasonCodes)
			: ApprovalDecision.Deny("approval.not-a-lead"));
	}

	private static async Task<bool> RefusedAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default)
	{
		try
		{
			await operation(cancellationToken).ConfigureAwait(false);
			Console.WriteLine("   UNEXPECTED: the operation was not refused.");
			return false;
		}
		catch (DeviceUnsupportedException exception)
		{
			Console.WriteLine($"   refused: {exception.Message}");
			return true;
		}
	}

	private static bool Expect(bool condition, string what)
	{
		Console.WriteLine(condition ? $"   ok: {what}" : $"   UNEXPECTED, not so: {what}");
		return condition;
	}

	private static async Task<bool> VerifyAuditAsync(string auditPath, CancellationToken cancellationToken = default)
	{
		Console.WriteLine("7. The audit trail.");
		foreach (string record in await File.ReadAllLinesAsync(auditPath, cancellationToken).ConfigureAwait(false))
		{
			Console.WriteLine($"   {record}");
		}

		FileStream stream = File.OpenRead(auditPath);
		await using ConfiguredAsyncDisposable disposal = stream.ConfigureAwait(false);
		AuditChainVerification verification = await AuditChainVerifier.VerifyAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
		return Expect(verification.IsValid && verification.Head.Count > 0, $"the chain of {verification.Head.Count} records verifies");
	}
}
