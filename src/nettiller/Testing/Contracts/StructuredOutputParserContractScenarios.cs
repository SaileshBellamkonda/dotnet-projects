// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="IStructuredOutputParser"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They check the parser side of the structured chain seam as <see cref="IStructuredOutputParser"/> documents it: a stable, non-blank name; a document for a call the parser covers; a
/// <see cref="StructuredParseStatus.NotFound"/> or <see cref="StructuredParseStatus.Failed"/> outcome, never an exception, for a call it does not cover or an output it cannot process, and never a document
/// with it; no exception for an empty output; <see cref="ArgumentNullException"/> for a missing argument; safety for concurrent calls; and no hang on a cancelled token. Whether a failure outcome carries
/// device text is not a scenario: the outcome type has no free text, so a parser cannot put any into it.
/// </para>
/// <para>
/// <b>Priority.</b> <c>Priority_IsInADocumentedBandAndStable</c> holds a parser to the rule that the chain relies on when it orders parsers once: the priority is a constant (the same on every read and after a call),
/// it is not negative (negative values are kept for a host that must be asked before every pack), and it is below <see cref="StructuredParserPriorities.CLI_ADAPTER"/> (1000), the slot of the adapter of the host's CLI parser,
/// unless the harness declares that the parser ranks with the adapter on purpose (<see cref="IStructuredOutputParserContractHarness.RanksWithTheCliAdapter"/>). The conventional values
/// <see cref="StructuredParserPriorities.COMMAND_PARSER"/> (100) and <see cref="StructuredParserPriorities.TEMPLATE"/> (200), and any value between 0 and 999, pass: they are the bands a pack is meant to use. Equal priorities are
/// legal and are asked in registration order, so the scenario does not demand a unique value.
/// </para>
/// <para>The set uses no reflection and no test framework; an adapter of the test framework in use runs each scenario as a test of the same name.</para>
/// </remarks>
public static class StructuredOutputParserContractScenarios
{
	/// <summary>Lists the scenarios of the structured output parser contract.</summary>
	/// <value>The scenarios, in the order of the contract: identity, priority, arguments, covered and uncovered calls, empty output, concurrency, cancellation.</value>
	public static IReadOnlyList<ContractScenario<IStructuredOutputParserContractHarness>> All { get; } =
	[
		new("Identity_IsStableAndNotBlank", "Name is a non-blank string and Name and Priority give the same answer on every read.", IdentityAsync),
		new("Priority_IsInADocumentedBandAndStable", "Priority is the same on every read and after a call, is not negative, and is below the priority of the CLI adapter unless the harness says the parser ranks with that adapter.", PriorityAsync),
		new("TryParse_WithANullArgument_ThrowsArgumentNull", "TryParse: a null platform, command or output is a programming error and fails with ArgumentNullException.", NullArgumentAsync),
		new("TryParse_ForACoveredCall_ReturnsAParsedDocument", "TryParse: a call the parser covers answers Parsed with a document and the reason None.", CoveredAsync),
		new("TryParse_ForAnUncoveredCall_ReturnsNotFoundOrFailedWithoutADocument", "TryParse: a call the parser does not cover answers NotFound or Failed with a reason and no document, and does not throw.", UncoveredAsync),
		new("TryParse_ForAnEmptyOutput_DoesNotThrow", "TryParse: an empty output is answered, not thrown at; it is never a document-less Parsed.", EmptyOutputAsync),
		new("TryParse_Concurrently_NeverFails", "A parser is shared by every call of the domain and must be safe for concurrent calls, with the same answer for the same call.", ConcurrentAsync),
		new("TryParse_WithACancelledToken_CancelsOrAnswersAsWithoutIt", "TryParse observes cancellation: it throws OperationCanceledException or, if it needs no wait, answers as it would without the token; it never fails otherwise.", CancelledTokenAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<IStructuredOutputParserContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<IStructuredOutputParserContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no structured output parser contract scenario named '{name}'.", nameof(name));
	}

	private static StructuredParseOutcome Parse(IStructuredOutputParserContractHarness harness, StructuredParserContractSample sample, CancellationToken cancellationToken = default) =>
		harness.Parser.TryParse(sample.Platform, sample.Command, sample.RawOutput, sample.Hostname, sample.TemplateName, cancellationToken);

	private static Task IdentityAsync(IStructuredOutputParserContractHarness harness, CancellationToken cancellationToken)
	{
		string name = harness.Parser.Name;
		int priority = harness.Parser.Priority;

		ContractCheck.True(!string.IsNullOrWhiteSpace(name), "Name is blank.");
		ContractCheck.EqualText(name, harness.Parser.Name, "Name on a second read");
		ContractCheck.Equal(priority, harness.Parser.Priority, "Priority on a second read");
		return Task.CompletedTask;
	}

	private static Task PriorityAsync(IStructuredOutputParserContractHarness harness, CancellationToken cancellationToken)
	{
		int priority = harness.Parser.Priority;

		ContractCheck.Equal(priority, harness.Parser.Priority, "Priority on a second read");
		_ = Parse(harness, harness.Covered, cancellationToken);
		ContractCheck.Equal(priority, harness.Parser.Priority, "Priority after a call");
		ContractCheck.True(priority >= 0, $"Priority {priority} is negative; negative values are kept for the host.");
		ContractCheck.True(
			priority < StructuredParserPriorities.CLI_ADAPTER || harness.RanksWithTheCliAdapter,
			$"Priority {priority} is not below the priority of the CLI adapter ({StructuredParserPriorities.CLI_ADAPTER}) and the harness does not say that the parser ranks with that adapter.");
		return Task.CompletedTask;
	}

	private static Task NullArgumentAsync(IStructuredOutputParserContractHarness harness, CancellationToken cancellationToken)
	{
		StructuredParserContractSample sample = harness.Covered;

		_ = ContractCheck.Throws<ArgumentNullException>(() => harness.Parser.TryParse(null!, sample.Command, sample.RawOutput, cancellationToken: cancellationToken), "TryParse(null platform)");
		_ = ContractCheck.Throws<ArgumentNullException>(() => harness.Parser.TryParse(sample.Platform, null!, sample.RawOutput, cancellationToken: cancellationToken), "TryParse(null command)");
		_ = ContractCheck.Throws<ArgumentNullException>(() => harness.Parser.TryParse(sample.Platform, sample.Command, null!, cancellationToken: cancellationToken), "TryParse(null output)");
		return Task.CompletedTask;
	}

	private static Task CoveredAsync(IStructuredOutputParserContractHarness harness, CancellationToken cancellationToken)
	{
		StructuredParseOutcome outcome = Parse(harness, harness.Covered, cancellationToken);

		ContractCheck.Equal(StructuredParseStatus.Parsed, outcome.Status, "the status for a call the parser covers");
		ContractCheck.NotNull(outcome.Node, "the document for a call the parser covers");
		ContractCheck.Equal(StructuredParseReason.None, outcome.Reason, "the reason for a call the parser covers");
		ContractCheck.Null(outcome.Message, "the message for a call the parser covers");
		return Task.CompletedTask;
	}

	private static Task UncoveredAsync(IStructuredOutputParserContractHarness harness, CancellationToken cancellationToken)
	{
		StructuredParseOutcome outcome = Parse(harness, harness.Uncovered, cancellationToken);

		ContractCheck.True(outcome.Status is StructuredParseStatus.NotFound or StructuredParseStatus.Failed, $"The status for a call the parser does not cover was {outcome.Status}, but it must be NotFound or Failed.");
		ContractCheck.Null(outcome.Node, "the document for a call the parser does not cover");
		ContractCheck.True(outcome.Reason != StructuredParseReason.None, "A failure outcome has the reason None.");
		ContractCheck.True(!string.IsNullOrWhiteSpace(outcome.Message), "A failure outcome has no message.");
		return Task.CompletedTask;
	}

	private static Task EmptyOutputAsync(IStructuredOutputParserContractHarness harness, CancellationToken cancellationToken)
	{
		StructuredParserContractSample sample = harness.Covered with { RawOutput = string.Empty };

		StructuredParseOutcome outcome = Parse(harness, sample, cancellationToken);

		if (outcome.Status == StructuredParseStatus.Parsed)
		{
			ContractCheck.NotNull(outcome.Node, "the document of a Parsed outcome for an empty output");
		}
		else
		{
			ContractCheck.Null(outcome.Node, "the document of a failure outcome for an empty output");
		}

		return Task.CompletedTask;
	}

	private static async Task ConcurrentAsync(IStructuredOutputParserContractHarness harness, CancellationToken cancellationToken)
	{
		Task<StructuredParseOutcome>[] calls = [.. Enumerable.Range(0, 16).Select(_ => Task.Run(() => Parse(harness, harness.Covered, cancellationToken), cancellationToken))];
		StructuredParseOutcome[] outcomes = await ContractCheck.CompletesWithinAsync(Task.WhenAll(calls), TimeSpan.FromSeconds(30), "sixteen concurrent TryParse calls", cancellationToken).ConfigureAwait(false);

		for (int index = 0; index < outcomes.Length; index++)
		{
			ContractCheck.Equal(StructuredParseStatus.Parsed, outcomes[index].Status, $"the status of concurrent call {index}");
			ContractCheck.NotNull(outcomes[index].Node, $"the document of concurrent call {index}");
		}
	}

	private static async Task CancelledTokenAsync(IStructuredOutputParserContractHarness harness, CancellationToken cancellationToken)
	{
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(false);

		try
		{
			StructuredParseOutcome outcome = Parse(harness, harness.Covered, cancelled.Token);

			ContractCheck.Equal(StructuredParseStatus.Parsed, outcome.Status, "the status of a call with a cancelled token that the parser answered");
		}
		catch (OperationCanceledException)
		{
			// Allowed: the parser observed the token.
		}
	}
}
