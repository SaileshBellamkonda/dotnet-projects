// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the command policy contract suite itself: a policy that keeps the contract passes every scenario, and the same policy made to break one clause fails the scenario of that clause, with a message that starts with
/// the name of the scenario. Every scenario has at least one such failing example, and the capabilities of a harness change the verdict as documented.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommandPolicyContractSuiteTests
{
	private const string ALLOWS = "Evaluate_OfAllowedCommands_Allows";

	private const string REFUSES = "Evaluate_OfARefusedCommand_RefusesWithACodeThatQuotesNoCommand";

	private const string ANYWHERE = "Evaluate_OfACallWithARefusedCommandAnywhere_Refuses";

	private const string NO_COMMAND = "Evaluate_OfACallWithNoCommand_LeavesTheListEmpty";

	private const string LIST_UNCHANGED = "Evaluate_OfAList_DoesNotChangeTheList";

	private const string CONCURRENT = "Evaluate_Concurrently_JudgesEachCallOnItsOwn";

	private enum Fault
	{
		None,
		RefusesAnAllowedCommand,
		AllowsARefusedCommand,
		QuotesTheCommandInTheReasonCode,
		QuotesTheCommandWithUnderscores,
		QuotesTheCommandWithoutSeparators,
		DeniesWithTheCodeFalse,
		JudgesOnlyTheFirstCommand,
		RefusesACallOfSeveralCommands,
		AnswersNullForNoCommand,
		ThrowsForNoCommand,
		ReversesTheList,
		MixesUpCallsInFlightTogether,
		ThrowsForAnAllowedCommand,
		AnswersNullForAnAllowedCommand,
		ThrowsForARefusedCommand,
		AnswersNullForARefusedCommand,
		AddsACommandToAnEmptyList,
		IgnoresTheFirstCommand,
		IgnoresTheMiddleCommands,
		IgnoresTheLastOfSeveralCommands,
		AllowsACallOfOnlyRefusedCommands,
	}

	// A policy broken in one place: the scenario that must fail, the name of the case, and what the message must say.
	private static readonly (string Scenario, Fault Fault, string Message)[] _failures =
	[
		(ALLOWS, Fault.RefusesAnAllowedCommand, "The policy refused the allowed command \"show clock\" sent as SendCommand with the reason code 'policy.denied'."),
		(ALLOWS, Fault.ThrowsForAnAllowedCommand, "The policy refused the allowed command \"show clock\" sent as SendCommand with the reason code 'policy.failed' (it threw InvalidOperationException, which the client takes as a denial)."),
		(ALLOWS, Fault.AnswersNullForAnAllowedCommand, "The policy refused the allowed command \"show clock\" sent as SendCommand with the reason code 'policy.failed' (it answered null, which the client takes as a denial)."),
		(REFUSES, Fault.AllowsARefusedCommand, "The policy allowed the refused command \"write erase\" sent as SendCommand."),
		(REFUSES, Fault.QuotesTheCommandInTheReasonCode, "The reason code 'policy.write-erase' that the policy gave for the refused command \"write erase\" sent as SendCommand quotes the command"),
		(REFUSES, Fault.QuotesTheCommandWithUnderscores, "The reason code 'policy.write_erase' that the policy gave for the refused command \"write erase\" sent as SendCommand quotes the command"),
		(REFUSES, Fault.QuotesTheCommandWithoutSeparators, "The reason code 'policy.writeerase' that the policy gave for the refused command \"write erase\" sent as SendCommand quotes the command"),
		(ANYWHERE, Fault.JudgesOnlyTheFirstCommand, "The policy allowed the call [allowed, refused] sent as SendCommands, but it must be refused: a command of it is refused."),
		(ANYWHERE, Fault.RefusesACallOfSeveralCommands, "The policy refused the call [allowed, allowed] sent as SendCommands, but it must be allowed: every command of it is allowed."),
		(ANYWHERE, Fault.IgnoresTheFirstCommand, "The policy allowed the call [refused, allowed] sent as SendCommands, but it must be refused: a command of it is refused."),
		(ANYWHERE, Fault.IgnoresTheMiddleCommands, "The policy allowed the call [allowed, refused, allowed] sent as SendCommands, but it must be refused: a command of it is refused."),
		(ANYWHERE, Fault.IgnoresTheLastOfSeveralCommands, "The policy allowed the call [allowed, allowed, refused] sent as SendCommands, but it must be refused: a command of it is refused."),
		(ANYWHERE, Fault.AllowsACallOfOnlyRefusedCommands, "The policy allowed the call [refused, refused] sent as SendCommands, but it must be refused: a command of it is refused."),
		(NO_COMMAND, Fault.AddsACommandToAnEmptyList, "The policy added 1 command(s) to the empty list of a call sent as SendCommands: it was [] and is [injected]."),
		(LIST_UNCHANGED, Fault.ReversesTheList, "The policy changed the list of commands it was given (as SendCommands): it was [write erase | show clock | write erase | show clock] and is [show clock | write erase | show clock | write erase]."),
		(CONCURRENT, Fault.MixesUpCallsInFlightTogether, "callers that ask together must each get the decision for their own call."),
	];

	/// <summary>Gets the failing examples: the scenario that must fail and the name of the fault.</summary>
	/// <value>One row for each example.</value>
	public static TheoryData<string, string> Failures
	{
		get
		{
			TheoryData<string, string> rows = new();
			foreach ((string scenario, Fault fault, _) in _failures)
			{
				rows.Add(scenario, fault.ToString());
			}

			return rows;
		}
	}

	/// <summary>Gets the scenarios of the suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios => [.. CommandPolicyContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a policy that keeps the contract passes every scenario, so that a failure below is caused by the one place where it was broken.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnAPolicyThatKeepsTheContract_Passes(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, new CommandPolicyContractCapabilities());

		// Act
		Exception? failure = await Record.ExceptionAsync(() => CommandPolicyContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a policy that throws or answers null is not failed by the scenarios that it does not decide: the interface says that the client turns each of these into a denial with the fixed code
	/// <c>policy.failed</c>, so the scenarios take the answer as that denial and judge what reaches the caller. A refused command that the policy fails on is refused all the same, and a call with no command that it fails on
	/// still leaves the list as it was.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <param name="faultName">The name of the fault.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(REFUSES, nameof(Fault.ThrowsForARefusedCommand))]
	[InlineData(REFUSES, nameof(Fault.AnswersNullForARefusedCommand))]
	[InlineData(NO_COMMAND, nameof(Fault.ThrowsForNoCommand))]
	[InlineData(NO_COMMAND, nameof(Fault.AnswersNullForNoCommand))]
	public async Task Scenario_OnAPolicyThatFailsClosed_Passes(string scenario, string faultName)
	{
		// Arrange
		await using BrokenHarness harness = new(Enum.Parse<Fault>(faultName), new CommandPolicyContractCapabilities());

		// Act
		Exception? failure = await Record.ExceptionAsync(() => CommandPolicyContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a refused command of two letters is not reported as quoted by a code that contains those two letters by chance: the comparison has a floor of three letters and digits.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task RefusesScenario_OnAShortCommandThatTheCodeContainsByChance_Passes()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.DeniesWithTheCodeFalse, new CommandPolicyContractCapabilities()) { WithShortRefused = true };

		// Act
		Exception? failure = await Record.ExceptionAsync(() => CommandPolicyContractScenarios.Find(REFUSES).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a policy broken in one place fails the scenario of that place with a message that starts with the name of the scenario and says where.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="faultName">The name of the fault.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Failures))]
	public async Task Scenario_OnABrokenPolicy_FailsWithTheNameOfTheScenario(string scenario, string faultName)
	{
		// Arrange
		Fault fault = Enum.Parse<Fault>(faultName);
		string expected = _failures.Single(row => row.Scenario == scenario && row.Fault == fault).Message;
		await using BrokenHarness harness = new(fault, new CommandPolicyContractCapabilities());

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => CommandPolicyContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that every scenario has at least one failing example.
	/// </summary>
	[Fact]
	public void Failures_CoverEveryScenario()
	{
		// Arrange
		string[] covered = [.. _failures.Select(static row => row.Scenario).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		string[] scenarios = [.. CommandPolicyContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(scenarios, covered);
	}

	/// <summary>
	/// Verifies the scenarios of the suite by a fixed list, so that a scenario cannot be dropped from the list without a test failing, and that every clause is a sentence.
	/// </summary>
	[Fact]
	public void Scenarios_AreTheSixOfTheContract_WithAClause()
	{
		// Assert
		Assert.Equal([ALLOWS, REFUSES, ANYWHERE, NO_COMMAND, LIST_UNCHANGED, CONCURRENT], CommandPolicyContractScenarios.All.Select(static scenario => scenario.Name));
		Assert.All(CommandPolicyContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}

	/// <summary>
	/// Verifies that a policy that judges a call as a whole is not held to the scenario that mixes allowed and refused commands in one call: the scenario is reported as not applicable, never as passed.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task AnywhereScenario_OnAPolicyThatJudgesTheCallAsAWhole_IsNotApplicable()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.RefusesACallOfSeveralCommands, new CommandPolicyContractCapabilities { JudgesEachCommandOnItsOwn = false });

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => CommandPolicyContractScenarios.Find(ANYWHERE).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("judges a call as a whole", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a policy that keeps state is not held to the scenario that asks from several callers at once: the scenario is reported as not applicable, never as passed.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task ConcurrentScenario_OnAPolicyThatKeepsState_IsNotApplicable()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.MixesUpCallsInFlightTogether, new CommandPolicyContractCapabilities { DecidesPerCall = false });

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => CommandPolicyContractScenarios.Find(CONCURRENT).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("keeps state", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a harness that lists no command to refuse has the scenarios that need one reported as not applicable, never as passed.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(REFUSES)]
	[InlineData(ANYWHERE)]
	[InlineData(LIST_UNCHANGED)]
	[InlineData(CONCURRENT)]
	public async Task Scenario_OnAHarnessWithoutRefusedCommands_IsNotApplicable(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, new CommandPolicyContractCapabilities()) { WithoutRefused = true };

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => CommandPolicyContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("lists no command that the policy refuses", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an unknown or blank scenario name is refused.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownOrBlankName_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentException>(static () => CommandPolicyContractScenarios.Find("No_Such_Scenario"));
		Assert.Throws<ArgumentException>(static () => CommandPolicyContractScenarios.Find(" "));
		Assert.Throws<ArgumentNullException>(static () => CommandPolicyContractScenarios.Find(null!));
	}

	private sealed class BrokenHarness(Fault fault, CommandPolicyContractCapabilities capabilities) : ICommandPolicyContractHarness
	{
		private readonly BrokenPolicy _policy = new(fault);

		public bool WithoutRefused { get; init; }

		public bool WithShortRefused { get; init; }

		public CommandPolicyContractCapabilities Capabilities { get; } = capabilities;

		public ICommandPolicy Policy => _policy;

		public IReadOnlyList<string> Allowed { get; } = ["show clock", "show version"];

		public IReadOnlyList<string> Denied => WithoutRefused ? [] : WithShortRefused ? ["ls"] : ["write erase", "delete flash:old.cfg"];

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class BrokenPolicy(Fault fault) : ICommandPolicy
	{
		private readonly TaskCompletionSource _pair = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _asked;

		private int _waiting;

		[SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits", Justification = "Evaluate is synchronous. A blocking Task.Wait makes the thread pool add a thread at once, so the partner call is not starved on a loaded runner, which a wait on an event does not.")]
		public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands)
		{
			ArgumentNullException.ThrowIfNull(commands);

			if (commands.Count == 0)
			{
				if (fault == Fault.ThrowsForNoCommand)
				{
					throw new InvalidOperationException("no decision");
				}

				if (fault == Fault.AnswersNullForNoCommand)
				{
					return null!;
				}

				if (fault == Fault.AddsACommandToAnEmptyList && commands is List<string> list)
				{
					list.Add("injected");
				}
			}

			if (commands.Count > 0 && !commands.Any(IsRefused) && fault is Fault.ThrowsForAnAllowedCommand or Fault.AnswersNullForAnAllowedCommand)
			{
				return fault == Fault.ThrowsForAnAllowedCommand ? throw new InvalidOperationException("no decision") : null!;
			}

			if (commands.Any(IsRefused) && fault is Fault.ThrowsForARefusedCommand or Fault.AnswersNullForARefusedCommand)
			{
				return fault == Fault.ThrowsForARefusedCommand ? throw new InvalidOperationException("no decision") : null!;
			}

			bool refused = fault switch
			{
				Fault.JudgesOnlyTheFirstCommand => commands.Count > 0 && IsRefused(commands[0]),
				Fault.IgnoresTheFirstCommand => commands.Skip(1).Any(IsRefused),
				Fault.IgnoresTheMiddleCommands => commands.Count > 0 && (IsRefused(commands[0]) || IsRefused(commands[^1])),
				Fault.IgnoresTheLastOfSeveralCommands => (commands.Count >= 3 ? commands.Take(commands.Count - 1) : commands).Any(IsRefused),
				Fault.AllowsACallOfOnlyRefusedCommands => commands.Any(IsRefused) && !(commands.Count > 1 && commands.All(IsRefused)),
				_ => commands.Any(IsRefused),
			};
			string first = commands.FirstOrDefault(IsRefused) ?? string.Empty;
			if (fault == Fault.AllowsARefusedCommand)
			{
				refused = false;
			}

			if (fault == Fault.RefusesAnAllowedCommand)
			{
				refused = true;
			}

			if (fault == Fault.RefusesACallOfSeveralCommands && commands.Count > 1)
			{
				refused = true;
			}

			if (fault == Fault.ReversesTheList && commands is string[] array)
			{
				Array.Reverse(array);
			}

			int number = fault == Fault.MixesUpCallsInFlightTogether ? Interlocked.Increment(ref _asked) : int.MaxValue;
			if (number <= 2)
			{
				// The first two calls are the pair: the first waits until the second arrives, so two calls are in flight together whatever the clock or the order in which the callers start. Both are answered the other way
				// round, but only when they really were in flight together: a call whose partner does not arrive within the bound, as when a runner executes the calls one after the other, is answered correctly, so that a runner
				// that does not bring the calls together does not meet the fault. The wait is bounded, and no other call waits.
				if (number == 1)
				{
					Volatile.Write(ref _waiting, 1);
					bool met = _pair.Task.Wait(TimeSpan.FromSeconds(10));
					Volatile.Write(ref _waiting, 0);
					if (met)
					{
						refused = !refused;
					}
				}
				else
				{
					bool overlapped = Volatile.Read(ref _waiting) == 1;
					_ = _pair.TrySetResult();
					if (overlapped)
					{
						refused = !refused;
					}
				}
			}

			if (!refused)
			{
				return CommandPolicyDecision.Allow();
			}

			return fault switch
			{
				Fault.QuotesTheCommandInTheReasonCode => CommandPolicyDecision.Deny("policy." + first.Replace(' ', '-')),
				Fault.QuotesTheCommandWithUnderscores => CommandPolicyDecision.Deny("policy." + first.Replace(' ', '_')),
				Fault.QuotesTheCommandWithoutSeparators => CommandPolicyDecision.Deny("policy." + first.Replace(" ", string.Empty, StringComparison.Ordinal)),
				Fault.DeniesWithTheCodeFalse => CommandPolicyDecision.Deny("policy.false"),
				_ => CommandPolicyDecision.Deny(),
			};
		}

		private static bool IsRefused(string command) => command is "write erase" or "delete flash:old.cfg" or "ls";
	}
}
