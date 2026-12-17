// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

using System.Globalization;
using GoldBull.NetTiller.Core.State;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the state source contract suite itself: a source that keeps the contract passes every scenario, and the same source made to break one clause fails the scenario of that clause, with a message that starts with
/// the name of the scenario. Every scenario has at least one such failing example. The source that keeps the contract is the reference double of these tests, because NetTiller.Core ships no state source and the sample has none.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StateSourceContractSuiteTests
{
	private const string GRAMMAR = "Name_OfTheSource_IsInsideTheGrammarOfNames";

	private const string STABLE = "Name_OfTheSource_IsTheSameOnEveryRead";

	private const string CONCURRENT = "Name_FromSeveralThreadsAtOnce_IsTheSame";

	private enum Fault
	{
		None,
		HasAnInvalidName,
		HasAnEmptyName,
		HasATooLongName,
		ChangesTheNameOnEveryRead,
		ChangesTheNameAfterTenReads,
	}

	// A source broken in one place: the scenario that must fail, the name of the case, and what the message must say.
	private static readonly (string Scenario, Fault Fault, string Message)[] _failures =
	[
		(GRAMMAR, Fault.HasAnInvalidName, "The name \"bad name!\" is not a name of a source"),
		(GRAMMAR, Fault.HasAnEmptyName, "The name \"\" is not a name of a source"),
		(GRAMMAR, Fault.HasATooLongName, "is not a name of a source: one to 64 letters, digits, dots, hyphens and underscores."),
		(STABLE, Fault.ChangesTheNameOnEveryRead, "the name of the source on a later read: expected \"state-1\" but was \"state-2\"."),
		(CONCURRENT, Fault.ChangesTheNameAfterTenReads, "the name of the source read from another thread: expected \"state-source\" but was \"state-late\"."),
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
	public static TheoryData<string> Scenarios => [.. StateSourceContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a source that keeps the contract passes every scenario, so that a failure below is caused by the one place where it was broken.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnASourceThatKeepsTheContract_Passes(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => StateSourceContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a source broken in one place fails the scenario of that place with a message that starts with the name of the scenario and says where.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="faultName">The name of the fault.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Failures))]
	public async Task Scenario_OnABrokenSource_FailsWithTheNameOfTheScenario(string scenario, string faultName)
	{
		// Arrange
		Fault fault = Enum.Parse<Fault>(faultName);
		string expected = _failures.Single(row => row.Scenario == scenario && row.Fault == fault).Message;
		await using BrokenHarness harness = new(fault);

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => StateSourceContractScenarios.Find(scenario).RunAsync(harness, Ct));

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
		string[] scenarios = [.. StateSourceContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(scenarios, covered);
	}

	/// <summary>
	/// Verifies the scenarios of the suite by a fixed list, so that a scenario cannot be dropped from the list without a test failing, and that every clause is a sentence.
	/// </summary>
	[Fact]
	public void Scenarios_AreTheThreeOfTheContract_WithAClause()
	{
		// Assert
		Assert.Equal([GRAMMAR, STABLE, CONCURRENT], StateSourceContractScenarios.All.Select(static scenario => scenario.Name));
		Assert.All(StateSourceContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}

	/// <summary>
	/// Verifies that a name of 64 characters, the longest the grammar allows, and a name made of every kind of character the grammar allows are accepted.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData("a")]
	[InlineData("Cli.Netconf-v2_ok")]
	[InlineData("0123456789012345678901234567890123456789012345678901234567890123")]
	public async Task GrammarScenario_OnANameInsideTheGrammar_Passes(string name)
	{
		// Arrange
		await using FixedNameHarness harness = new(name);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => StateSourceContractScenarios.Find(GRAMMAR).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that unknown or blank scenario names are refused.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownOrBlankName_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentException>(static () => StateSourceContractScenarios.Find("No_Such_Scenario"));
		Assert.Throws<ArgumentException>(static () => StateSourceContractScenarios.Find(" "));
		Assert.Throws<ArgumentNullException>(static () => StateSourceContractScenarios.Find(null!));
	}

	private sealed class BrokenHarness(Fault fault) : IStateSourceContractHarness
	{
		public IStateSource Source { get; } = new BrokenSource(fault);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class FixedNameHarness(string name) : IStateSourceContractHarness
	{
		public IStateSource Source { get; } = new FixedNameSource(name);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class FixedNameSource(string name) : IStateSource
	{
		public string Name => name;
	}

	private sealed class BrokenSource(Fault fault) : IStateSource
	{
		private int _reads;

		public string Name
		{
			get
			{
				int read = Interlocked.Increment(ref _reads);
				return fault switch
				{
					Fault.HasAnInvalidName => "bad name!",
					Fault.HasAnEmptyName => string.Empty,
					Fault.HasATooLongName => new string('a', 65),
					Fault.ChangesTheNameOnEveryRead => "state-" + read.ToString(CultureInfo.InvariantCulture),
					Fault.ChangesTheNameAfterTenReads when read > 10 => "state-late",
					_ => "state-source",
				};
			}
		}
	}
}
