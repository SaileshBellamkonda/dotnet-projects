// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Runs the structured output parser scenarios of the package against a parser that is written in this project, so that the package itself shows that the scenarios pass for a parser that keeps the contract and
/// fail, with the clause named, for one that breaks it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserContractRunTests
{
	private const string PRIORITY = "Priority_IsInADocumentedBandAndStable";
	private const string CANCELLED_TOKEN = "TryParse_WithACancelledToken_CancelsOrAnswersAsWithoutIt";

	/// <summary>Gets the names of the scenarios of the set, for the theory that runs every one of them.</summary>
	/// <returns>One row per scenario.</returns>
	public static TheoryData<string> ScenarioNames()
	{
		TheoryData<string> names = [];
		foreach (ContractScenario<IStructuredOutputParserContractHarness> scenario in StructuredOutputParserContractScenarios.All)
		{
			names.Add(scenario.Name);
		}

		return names;
	}

	/// <summary>
	/// Verifies that every scenario of the set passes for a parser that keeps the contract.
	/// </summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(ScenarioNames))]
	public async Task Scenario_OnAParserThatKeepsTheContract_Passes(string name)
	{
		// Arrange
		await using Harness harness = new(priority: 100, observesCancellation: false);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => Run(harness, name));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that the cancellation scenario passes for a parser that observes the token.
	/// </summary>
	[Fact]
	public async Task CancelledTokenScenario_OnAParserThatObservesTheToken_Passes()
	{
		// Arrange
		await using Harness harness = new(priority: 100, observesCancellation: true);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => Run(harness, CANCELLED_TOKEN));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a parser that ranks with the adapter of the host passes the priority scenario only when the harness says so, which is a default member of the harness interface that is false.
	/// </summary>
	[Fact]
	public async Task PriorityScenario_OnAParserThatRanksWithTheCliAdapter_FailsUnlessTheHarnessSaysSo()
	{
		// Arrange
		await using Harness harness = new(priority: StructuredParserPriorities.CLI_ADAPTER, observesCancellation: false);

		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => Run(harness, PRIORITY));

		// Assert
		Assert.False(((IStructuredOutputParserContractHarness)harness).RanksWithTheCliAdapter);
		Assert.Contains("is not below the priority of the CLI adapter", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the lookup of a scenario refuses a name that no scenario has.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownName_Refuses()
	{
		// Arrange / Act
		ArgumentException unknown = Assert.Throws<ArgumentException>(static () => StructuredOutputParserContractScenarios.Find("no such scenario"));

		// Assert
		Assert.Equal("name", unknown.ParamName);
		Assert.Contains("no such scenario", unknown.Message, StringComparison.Ordinal);
	}

	private static Task Run(Harness harness, string name) => StructuredOutputParserContractScenarios.Find(name).RunAsync(harness, TestContext.Current.CancellationToken);

	// A parser that covers the platform "covered" with an empty document, also for an empty output, and does not cover any other platform.
	private sealed class ReferenceParser(int priority, bool observesCancellation) : IStructuredOutputParser
	{
		public string Name => "reference";

		public int Priority => priority;

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(platform);
			ArgumentNullException.ThrowIfNull(command);
			ArgumentNullException.ThrowIfNull(rawOutput);

			if (observesCancellation)
			{
				cancellationToken.ThrowIfCancellationRequested();
			}

			return string.Equals(platform, "covered", StringComparison.Ordinal) ? StructuredParseOutcome.Parsed(new JsonObject()) : StructuredParseOutcome.NotFound();
		}
	}

	// The harness does not override RanksWithTheCliAdapter, so the default of the interface applies.
	private sealed class Harness(int priority, bool observesCancellation) : IStructuredOutputParserContractHarness
	{
		public IStructuredOutputParser Parser { get; } = new ReferenceParser(priority, observesCancellation);

		public StructuredParserContractSample Covered { get; } = new("covered", "show version", "Version 1.0");

		public StructuredParserContractSample Uncovered { get; } = new("other", "show version", "Version 1.0");

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
