// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the scenario <c>Priority_IsInADocumentedBandAndStable</c> of the structured output parser contract suite: parsers of the tests' own making that sit in a band pass it, and each way of leaving the band, or of
/// changing the priority between reads, fails it with a message that says what is wrong.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructuredParserPriorityScenarioTests
{
	private const string SCENARIO = "Priority_IsInADocumentedBandAndStable";

	private sealed class Harness(IStructuredOutputParser parser, bool ranksWithTheCliAdapter = false) : IStructuredOutputParserContractHarness
	{
		public IStructuredOutputParser Parser { get; } = parser;

		public bool RanksWithTheCliAdapter { get; } = ranksWithTheCliAdapter;

		public StructuredParserContractSample Covered { get; } = new("cisco_ios", "show version", "version 15.2");

		public StructuredParserContractSample Uncovered { get; } = new("cisco_ios", "show nothing", "nothing here");

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	/// <summary>A parser whose priority is read from a function, so a test can make it change between reads.</summary>
	private sealed class PrioritizedParser(Func<int> priority) : IStructuredOutputParser
	{
		public string Name => "prioritized";

		public int Priority => priority();

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			StructuredParseOutcome.NotFound();
	}

	private static PrioritizedParser ParserAt(int priority) => new(() => priority);

	private static async Task RunAsync(IStructuredOutputParser parser, bool ranksWithTheCliAdapter = false)
	{
		await using Harness harness = new(parser, ranksWithTheCliAdapter);
		await StructuredOutputParserContractScenarios.Find(SCENARIO).RunAsync(harness, TestContext.Current.CancellationToken);
	}

	/// <summary>
	/// Verifies that the scenario is part of the suite, with a clause that states the band rule.
	/// </summary>
	[Fact]
	public void Scenario_IsListed_AndStatesTheBandRule()
	{
		// Act
		ContractScenario<IStructuredOutputParserContractHarness> scenario = StructuredOutputParserContractScenarios.Find(SCENARIO);

		// Assert
		Assert.Contains(scenario, StructuredOutputParserContractScenarios.All);
		Assert.Contains("negative", scenario.Clause, StringComparison.Ordinal);
		Assert.Contains("CLI adapter", scenario.Clause, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the conventional bands, the values between them and the lowest priority pass.
	/// </summary>
	/// <param name="priority">The priority of the parser.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(StructuredParserPriorities.COMMAND_PARSER)]
	[InlineData(150)]
	[InlineData(StructuredParserPriorities.TEMPLATE)]
	[InlineData(StructuredParserPriorities.CLI_ADAPTER - 1)]
	public async Task Scenario_ForAPriorityInsideTheBands_Passes(int priority)
	{
		// Act and Assert
		await RunAsync(ParserAt(priority));
	}

	/// <summary>
	/// Verifies that a negative priority fails: negative values are kept for the host.
	/// </summary>
	/// <param name="priority">The priority of the parser.</param>
	[Theory]
	[InlineData(-1)]
	[InlineData(int.MinValue)]
	public async Task Scenario_ForANegativePriority_Fails(int priority)
	{
		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => RunAsync(ParserAt(priority)));

		// Assert
		Assert.StartsWith(SCENARIO + ": ", violation.Message, StringComparison.Ordinal);
		Assert.Contains("negative", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a priority at or above the CLI adapter band fails unless the harness says the parser belongs there.
	/// </summary>
	/// <param name="priority">The priority of the parser.</param>
	[Theory]
	[InlineData(StructuredParserPriorities.CLI_ADAPTER)]
	[InlineData(StructuredParserPriorities.CLI_ADAPTER + 1)]
	[InlineData(int.MaxValue)]
	public async Task Scenario_ForAPriorityAtOrAboveTheCliAdapter_FailsUnlessTheHarnessIntendsIt(int priority)
	{
		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => RunAsync(ParserAt(priority)));
		await RunAsync(ParserAt(priority), ranksWithTheCliAdapter: true);

		// Assert
		Assert.Contains("CLI adapter", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a priority that changes between two reads fails, since the chain reads it once when it sorts.
	/// </summary>
	[Fact]
	public async Task Scenario_ForAPriorityThatChangesBetweenReads_Fails()
	{
		// Arrange
		int reads = 0;
		PrioritizedParser parser = new(() => StructuredParserPriorities.COMMAND_PARSER + reads++);

		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => RunAsync(parser));

		// Assert
		Assert.Contains("Priority", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a priority that changes only after a parse call fails: the value must not depend on use.
	/// </summary>
	[Fact]
	public async Task Scenario_ForAPriorityThatChangesAfterAParse_Fails()
	{
		// Arrange
		ParseCountingParser parser = new();

		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => RunAsync(parser));

		// Assert
		Assert.Contains("Priority", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>A parser that raises its own priority each time it is asked to parse.</summary>
	private sealed class ParseCountingParser : IStructuredOutputParser
	{
		private int _parses;

		public string Name => "counting";

		public int Priority => StructuredParserPriorities.COMMAND_PARSER + _parses;

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
		{
			_parses++;
			return StructuredParseOutcome.NotFound();
		}
	}
}
