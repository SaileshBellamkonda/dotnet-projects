// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.CompilerServices;
using GoldBull.NetTiller.Core.State;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the inventory source contract suite itself: a source that keeps the contract passes every scenario, and the same source made to break one clause fails the scenario of that clause, with a message that starts with
/// the name of the scenario. Every scenario has at least one such failing example, and the capabilities of a harness change the verdict as documented.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceInventorySourceContractSuiteTests
{
	private const string NAME = "Name_OfTheSource_IsInsideTheGrammarOfNames";

	private const string LISTS = "ListAsync_OfTheSource_GivesTheEntriesInTheOrderOfTheSource";

	private const string TWICE = "ListAsync_Twice_GivesTheSameListing";

	private const string CONCURRENT = "ListAsync_FromSeveralCallersAtOnce_GivesEachTheWholeListing";

	private const string CANCELLED = "ListAsync_WithACancelledToken_EndsWithACancellation";

	private const string FAILING = "ListAsync_WhenTheSourceCannotList_FailsFromTheEnumerationBeforeTheFirstEntry";

	private enum Fault
	{
		None,
		HasAnInvalidName,
		ChangesTheNameOnEveryRead,
		ListsInTheWrongOrder,
		DropsTheLastEntry,
		ListsANameTwiceIgnoringCase,
		ListsAnEntryThatDoesNotConvert,
		DropsAnEntryOnTheSecondListing,
		ListsNothingToCallersInFlightTogether,
		IgnoresACancelledToken,
		ThrowsAnotherExceptionOnACancelledToken,
		ThrowsFromTheCall,
		YieldsAnEntryBeforeFailing,
		EndsWithoutFailing,
		LeaksAnAddressInTheMessage,
		LeaksAPathInTheInnerException,
	}

	// A source broken in one place: the scenario that must fail, the name of the case, and what the message must say.
	private static readonly (string Scenario, Fault Fault, string Message)[] _failures =
	[
		(NAME, Fault.HasAnInvalidName, "The name \"bad name!\" is not a name of a source"),
		(NAME, Fault.ChangesTheNameOnEveryRead, "the name of the source on a later read: expected \"source-1\" but was \"source-2\"."),
		(LISTS, Fault.ListsInTheWrongOrder, "The entry number 1 of the listing of the source is \"dc-edge-3\", which is not the entry \"dc-core-1\" that the source lists there"),
		(LISTS, Fault.DropsTheLastEntry, "the number of entries in the listing of the source: expected 3 but was 2"),
		(LISTS, Fault.ListsANameTwiceIgnoringCase, "The name \"DC-CORE-1\" is listed more than once, ignoring case"),
		(LISTS, Fault.ListsAnEntryThatDoesNotConvert, "The entry \"dc-bad\" does not convert to a device target"),
		(TWICE, Fault.DropsAnEntryOnTheSecondListing, "the number of entries in the second listing of the source: expected 3 but was 2"),
		(CONCURRENT, Fault.ListsNothingToCallersInFlightTogether, "the number of entries in the listing of concurrent caller"),
		(CANCELLED, Fault.IgnoresACancelledToken, "ListAsync with a cancelled token handed over 3 entries and ended without a cancellation"),
		(CANCELLED, Fault.ThrowsAnotherExceptionOnACancelledToken, "ListAsync with a cancelled token threw InvalidOperationException, but it must end with an OperationCanceledException."),
		(FAILING, Fault.ThrowsFromTheCall, "ListAsync of a source that cannot list threw IOException from the call; a failure is reported from the enumeration"),
		(FAILING, Fault.YieldsAnEntryBeforeFailing, "The source handed over 1 entry before it failed"),
		(FAILING, Fault.EndsWithoutFailing, "The enumeration of a source that cannot list ended after 0 entries without a failure"),
		(FAILING, Fault.LeaksAnAddressInTheMessage, "The IOException that the source threw holds a name, an address or a path of the inventory in its message"),
		(FAILING, Fault.LeaksAPathInTheInnerException, "The FileNotFoundException that the source threw holds a name, an address or a path of the inventory in its message"),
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
	public static TheoryData<string> Scenarios => [.. DeviceInventorySourceContractScenarios.All.Select(static scenario => scenario.Name)];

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
		await using BrokenHarness harness = new(Fault.None, canFail: true);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => DeviceInventorySourceContractScenarios.Find(scenario).RunAsync(harness, Ct));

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
		await using BrokenHarness harness = new(fault, canFail: true);

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => DeviceInventorySourceContractScenarios.Find(scenario).RunAsync(harness, Ct));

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
		string[] scenarios = [.. DeviceInventorySourceContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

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
		Assert.Equal([NAME, LISTS, TWICE, CONCURRENT, CANCELLED, FAILING], DeviceInventorySourceContractScenarios.All.Select(static scenario => scenario.Name));
		Assert.All(DeviceInventorySourceContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}

	/// <summary>
	/// Verifies that a harness that cannot make its source fail has the scenario of the failing listing reported as not applicable, never as passed.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task FailingScenario_WhenTheHarnessCannotFailTheSource_IsNotApplicable()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, canFail: false);

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => DeviceInventorySourceContractScenarios.Find(FAILING).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("cannot make the source fail", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a harness that lists no entry has the scenarios that need one reported as not applicable, never as passed.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(LISTS)]
	[InlineData(TWICE)]
	[InlineData(CONCURRENT)]
	[InlineData(CANCELLED)]
	public async Task Scenario_OnAHarnessWithoutEntries_IsNotApplicable(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, canFail: true) { WithoutEntries = true };

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => DeviceInventorySourceContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("lists no entry", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an unknown or blank scenario name is refused.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownOrBlankName_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentException>(static () => DeviceInventorySourceContractScenarios.Find("No_Such_Scenario"));
		Assert.Throws<ArgumentException>(static () => DeviceInventorySourceContractScenarios.Find(" "));
		Assert.Throws<ArgumentNullException>(static () => DeviceInventorySourceContractScenarios.Find(null!));
	}

	private static DeviceInventoryEntry Entry(string name, string host, int? port = null, string? deviceType = null) => new() { Name = name, Host = host, Port = port, DeviceType = deviceType };

	private sealed class BrokenHarness(Fault fault, bool canFail) : IDeviceInventorySourceContractHarness
	{
		public bool WithoutEntries { get; init; }

		public DeviceInventorySourceContractCapabilities Capabilities { get; } = new() { CanFail = canFail };

		public IDeviceInventorySource Source { get; } = new BrokenSource(fault, failing: false, ListedBy(fault));

		public IReadOnlyList<DeviceInventoryEntry> Entries => WithoutEntries ? [] : ListedBy(fault);

		public IReadOnlyList<string> Sensitive { get; } = ["dc-core", "10.20.0", "inventory.csv"];

		public ValueTask<IDeviceInventorySource> CreateSourceThatCannotListAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<IDeviceInventorySource>(new BrokenSource(fault, failing: true, ListedBy(fault)));

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		// What the source lists: a fault that is about the content of the listing is written into the harness list as well, because the source lists what the harness says it lists.
		private static List<DeviceInventoryEntry> ListedBy(Fault fault) => fault switch
		{
			Fault.ListsANameTwiceIgnoringCase => [Entry("dc-core-1", "10.20.0.1"), Entry("DC-CORE-1", "10.20.0.2"), Entry("dc-edge-3", "10.20.0.3")],
			Fault.ListsAnEntryThatDoesNotConvert => [Entry("dc-core-1", "10.20.0.1"), Entry("dc-bad", "10.20.0.2 "), Entry("dc-edge-3", "10.20.0.3")],
			_ => [Entry("dc-core-1", "10.20.0.1", 22, "cisco_ios"), Entry("dc-core-2", "10.20.0.2"), Entry("dc-edge-3", "10.20.0.3", 830, "junos")],
		};
	}

	private sealed class BrokenSource(Fault fault, bool failing, List<DeviceInventoryEntry> entries) : IDeviceInventorySource
	{
		private readonly TaskCompletionSource _firstPair = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _reads;

		private int _listings;

		public string Name => fault switch
		{
			Fault.HasAnInvalidName => "bad name!",
			Fault.ChangesTheNameOnEveryRead => "source-" + Interlocked.Increment(ref _reads).ToString(CultureInfo.InvariantCulture),
			_ => "double",
		};

		public IAsyncEnumerable<DeviceInventoryEntry> ListAsync(CancellationToken cancellationToken)
		{
			if (failing && fault == Fault.ThrowsFromTheCall)
			{
				throw new IOException("the inventory cannot be read");
			}

			return Iterate(cancellationToken);
		}

		private async IAsyncEnumerable<DeviceInventoryEntry> Iterate([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			if (cancellationToken.IsCancellationRequested && fault == Fault.ThrowsAnotherExceptionOnACancelledToken)
			{
				throw new InvalidOperationException("cancelled");
			}

			if (fault != Fault.IgnoresACancelledToken)
			{
				cancellationToken.ThrowIfCancellationRequested();
			}

			int listing = Interlocked.Increment(ref _listings);
			if (failing)
			{
				switch (fault)
				{
					case Fault.YieldsAnEntryBeforeFailing:
						yield return entries[0];
						throw new IOException("the inventory cannot be read");
					case Fault.EndsWithoutFailing:
						yield break;
					case Fault.LeaksAnAddressInTheMessage:
						throw new IOException("cannot read the inventory of 10.20.0.1");
					case Fault.LeaksAPathInTheInnerException:
						throw new IOException("the inventory cannot be read", new FileNotFoundException("no file inventory.csv"));
					default:
						throw new IOException("the inventory cannot be read");
				}
			}

			if (fault == Fault.ListsNothingToCallersInFlightTogether && listing <= 2)
			{
				// The first two listings are the pair: the first waits until the second starts, so two listings are in flight together whatever the clock or the order in which the callers start; both are cut short.
				// No other listing waits, so no listing after the pair is left waiting for a partner that does not come.
				if (listing == 1)
				{
					await _firstPair.Task.WaitAsync(cancellationToken);
				}
				else
				{
					_firstPair.SetResult();
				}

				yield break;
			}

			IEnumerable<DeviceInventoryEntry> listed = fault switch
			{
				Fault.ListsInTheWrongOrder => entries.AsEnumerable().Reverse(),
				Fault.DropsTheLastEntry => entries.Take(entries.Count - 1),
				Fault.DropsAnEntryOnTheSecondListing when listing >= 2 => entries.Take(entries.Count - 1),
				_ => entries,
			};

			foreach (DeviceInventoryEntry entry in listed)
			{
				yield return entry;
			}
		}
	}
}
