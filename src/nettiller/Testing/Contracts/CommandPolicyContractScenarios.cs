// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="ICommandPolicy"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They check the policy side of the command policy seam as <see cref="ICommandPolicy"/> documents it: a command that the policy allows is allowed and one that it refuses is refused, for every kind of call that carries commands
/// of a caller; a call is refused when any command of it is refused, wherever the command stands; a call with no command is still asked and its empty list stays empty; a refusal quotes no command in its reason code; the list of
/// commands is not changed; and callers that ask at the same time each get the decision for their own call. A policy that throws or answers <see langword="null"/> denies the request with the fixed reason code
/// <c>policy.failed</c>: the interface documents that the client does so, so the scenarios take such an answer as that denial and judge what reaches the caller, and never fail a policy for it. A call of several commands is
/// sent only under the kinds that the interface documents as carrying several (a batch and a configuration send), because a single command or a configuration read carries one command.
/// </para>
/// <para>
/// A scenario that finds a clause broken throws <see cref="ContractViolationException"/>, so the message starts with the name of the scenario. The scenarios never read a clock: a scenario that needs calls in flight together
/// brings them together with a handshake. The set uses no reflection and no test framework.
/// </para>
/// </remarks>
public static class CommandPolicyContractScenarios
{
	private const int CALLERS = 16;

	// The reason code that the interface documents for a policy that throws or answers null.
	private const string FAILED_CODE = "policy.failed";

	// A command of fewer letters and digits than this is not looked for in a reason code, because the words of an ordinary code contain two letters by chance ("ls" in "policy.false").
	private const int MIN_QUOTED_LENGTH = 3;

	// The kinds of call that carry commands of a caller: the policy is asked for these and no other.
	private static readonly DeviceOperationKind[] _kinds = [DeviceOperationKind.SendCommand, DeviceOperationKind.SendCommands, DeviceOperationKind.SendConfig, DeviceOperationKind.GetConfig];

	// The kinds of call that the interface documents as carrying several commands, or none: a batch and a configuration send. SendCommand carries one command and GetConfig one command of the caller.
	private static readonly DeviceOperationKind[] _manyKinds = [DeviceOperationKind.SendCommands, DeviceOperationKind.SendConfig];

	/// <summary>Lists the scenarios of the command policy contract.</summary>
	/// <value>The scenarios, in the order of the contract: allowed commands, refused commands, a call that mixes both, a call with no command, the list of commands, concurrency.</value>
	public static IReadOnlyList<ContractScenario<ICommandPolicyContractHarness>> All { get; } =
	[
		new("Evaluate_OfAllowedCommands_Allows", "A command that the policy allows is answered with an allowance, whichever kind of call carries it: one command, several commands, a configuration send or a configuration read.", AllowsAsync),
		new("Evaluate_OfARefusedCommand_RefusesWithACodeThatQuotesNoCommand", "A command that the policy refuses is answered with a refusal that carries a reason code, whichever kind of call carries it, and the code quotes no command: a refusal reaches the caller as fixed text with the reason code and nothing else, never the command, the line or the pattern.", RefusesAsync),
		new("Evaluate_OfACallWithARefusedCommandAnywhere_Refuses", "A call is refused when any command of it is refused, wherever the command stands in the list and whatever the commands around it are, and allowed when every command of it is allowed.", AnywhereAsync),
		new("Evaluate_OfACallWithNoCommand_LeavesTheListEmpty", "The policy is asked even for a call with no command (an empty batch, a configuration send with no line), because it may refuse a kind of call as a whole; whatever it decides, and also when it fails, which the client takes as a denial, it adds nothing to the list that belongs to the caller and the other policies.", NoCommandAsync),
		new("Evaluate_OfAList_DoesNotChangeTheList", "The list of commands belongs to the caller and the other policies: the policy leaves its items and their order as they were.", ListUnchangedAsync),
		new("Evaluate_Concurrently_JudgesEachCallOnItsOwn", "A policy is shared by every caller, so callers that ask at the same time each get the decision for their own call: a refused command is not let through by an allowed one, and the other way round.", ConcurrentAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<ICommandPolicyContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<ICommandPolicyContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no command policy contract scenario named '{name}'.", nameof(name));
	}

	private static Task AllowsAsync(ICommandPolicyContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Allowed.Count > 0, "The harness lists no command that the policy allows.");

		foreach (DeviceOperationKind kind in _kinds)
		{
			foreach (string command in harness.Allowed)
			{
				Judged judged = Judge(harness.Policy, kind, [command]);
				ContractCheck.True(judged.Allowed, $"The policy refused the allowed command {ContractCheck.Describe(command)} sent as {kind} with the reason code '{judged.ReasonCode}'{judged.Because}.");
			}
		}

		return Task.CompletedTask;
	}

	private static Task RefusesAsync(ICommandPolicyContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Denied.Count > 0, "The harness lists no command that the policy refuses.");

		foreach (DeviceOperationKind kind in _kinds)
		{
			foreach (string command in harness.Denied)
			{
				Judged judged = Judge(harness.Policy, kind, [command]);
				ContractCheck.False(judged.Allowed, $"The policy allowed the refused command {ContractCheck.Describe(command)} sent as {kind}.");

				// A reason code has the grammar of lower-case letters, digits and single separators (CommandPolicyDecision refuses any other code), so a command can only appear in a code written with those characters and any separator, or none, between its words.
				string form = Squeezed(command);
				ContractCheck.False(form.Length >= MIN_QUOTED_LENGTH && Squeezed(judged.ReasonCode).Contains(form, StringComparison.Ordinal), $"The reason code '{judged.ReasonCode}' that the policy gave for the refused command {ContractCheck.Describe(command)} sent as {kind} quotes the command, written with the characters of a reason code; the reason code reaches the caller, who must never see the command.");
			}
		}

		return Task.CompletedTask;
	}

	private static Task AnywhereAsync(ICommandPolicyContractHarness harness, CancellationToken cancellationToken)
	{
		RequireBoth(harness);
		ContractCheck.Requires(harness.Capabilities.JudgesEachCommandOnItsOwn, "The policy judges a call as a whole, so a refused command among allowed ones does not decide the call.");

		string allowed = harness.Allowed[0];
		string denied = harness.Denied[0];
		(string[] Commands, bool Allowed)[] calls = [([allowed, allowed], true), ([denied, allowed], false), ([allowed, denied], false), ([allowed, denied, allowed], false), ([denied, denied], false), ([allowed, allowed, denied], false)];
		foreach (DeviceOperationKind kind in _manyKinds)
		{
			foreach ((string[] commands, bool expectAllowed) in calls)
			{
				Judged judged = Judge(harness.Policy, kind, commands);
				ContractCheck.True(
					judged.Allowed == expectAllowed,
					$"The policy {(judged.Allowed ? "allowed" : "refused")} the call {Describe(commands, allowed, denied)} sent as {kind}{judged.Because}, but it must be {(expectAllowed ? "allowed: every command of it is allowed" : "refused: a command of it is refused")}.");
			}
		}

		return Task.CompletedTask;
	}

	private static Task NoCommandAsync(ICommandPolicyContractHarness harness, CancellationToken cancellationToken)
	{
		foreach (DeviceOperationKind kind in _manyKinds)
		{
			List<string> commands = [];
			_ = Judge(harness.Policy, kind, commands);
			ContractCheck.True(commands.Count == 0, $"The policy added {commands.Count} command(s) to the empty list of a call sent as {kind}: it was [] and is [{string.Join(" | ", commands)}].");
		}

		return Task.CompletedTask;
	}

	private static Task ListUnchangedAsync(ICommandPolicyContractHarness harness, CancellationToken cancellationToken)
	{
		RequireBoth(harness);

		string[] given = [harness.Denied[0], harness.Allowed[0], harness.Denied[0], harness.Allowed[0]];
		string[] copy = [.. given];
		foreach (DeviceOperationKind kind in _manyKinds)
		{
			_ = Judge(harness.Policy, kind, given);
			ContractCheck.True(given.SequenceEqual(copy, StringComparer.Ordinal), $"The policy changed the list of commands it was given (as {kind}): it was [{string.Join(" | ", copy)}] and is [{string.Join(" | ", given)}].");
		}

		return Task.CompletedTask;
	}

	private static async Task ConcurrentAsync(ICommandPolicyContractHarness harness, CancellationToken cancellationToken)
	{
		RequireBoth(harness);
		ContractCheck.Requires(harness.Capabilities.DecidesPerCall, "The policy keeps state, so callers that ask at the same time may be answered differently.");

		List<Func<Task>> callers = [];
		for (int caller = 0; caller < CALLERS; caller++)
		{
			bool allowed = caller % 2 == 0;
			string command = allowed ? harness.Allowed[caller / 2 % harness.Allowed.Count] : harness.Denied[caller / 2 % harness.Denied.Count];
			DeviceOperationKind kind = _kinds[caller % _kinds.Length];
			callers.Add(() =>
			{
				Judged judged = Judge(harness.Policy, kind, [command]);
				ContractCheck.True(judged.Allowed == allowed, $"A concurrent Evaluate {(judged.Allowed ? "allowed" : "refused")} the command {ContractCheck.Describe(command)}, but it must be {(allowed ? "allowed" : "refused")}: callers that ask together must each get the decision for their own call.");
				return Task.CompletedTask;
			});
		}

		await SeamContractSupport.RunTogetherAsync(callers, "concurrent calls from several callers", cancellationToken).ConfigureAwait(false);
	}

	private static void RequireBoth(ICommandPolicyContractHarness harness)
	{
		ContractCheck.Requires(harness.Allowed.Count > 0, "The harness lists no command that the policy allows.");
		ContractCheck.Requires(harness.Denied.Count > 0, "The harness lists no command that the policy refuses.");
	}

	// What a caller of the client gets from a policy: its decision as it is, and a denial with the fixed code policy.failed when the policy throws or answers null.
	private static Judged Judge(ICommandPolicy policy, DeviceOperationKind kind, IReadOnlyList<string> commands)
	{
		PolicyContext context = new()
		{
			Kind = kind,
			Host = "policy-host.example.net",
			Port = 22,
			DeviceType = "cisco_ios",
			Identity = "policy-device",
			CommandCount = commands.Count,
		};

		try
		{
			CommandPolicyDecision? decision = policy.Evaluate(context, commands);
			return decision is null ? new Judged(CommandPolicyDecision.Deny(FAILED_CODE), "answered null") : new Judged(decision, null);
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException))
		{
			return new Judged(CommandPolicyDecision.Deny(FAILED_CODE), $"threw {ex.GetType().Name}");
		}
	}

	// A text reduced to its letters and digits in upper case, which is how a command and a reason code are compared: a code writes the words of a command with any separator of its grammar, or with none.
	private static string Squeezed(string text) => string.Concat(text.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();

	private sealed record Judged(CommandPolicyDecision Decision, string? Failure)
	{
		public bool Allowed => Decision.Allowed;

		public string ReasonCode => Decision.ReasonCode;

		// A note for a message when the policy failed instead of deciding.
		public string Because => Failure is null ? string.Empty : $" (it {Failure}, which the client takes as a denial)";
	}

	private static string Describe(string[] commands, string allowed, string denied) =>
		"[" + string.Join(", ", commands.Select(command => string.Equals(command, allowed, StringComparison.Ordinal) ? "allowed" : string.Equals(command, denied, StringComparison.Ordinal) ? "refused" : "other")) + "]";
}
