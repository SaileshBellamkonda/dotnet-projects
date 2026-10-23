// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Logging;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Guards for the scenario of what a package does besides calling verbs (<see cref="FeatureVerbContractScenarios.PackageSeams"/>): the scenario passes on a package written the right way, is not applicable to a harness that lists
/// nothing for it, and fails, by the name of the scenario, on a log block that a package does not keep.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PackageSeamContractGuardTests
{
	private const string LOG_BLOCK = "LogBlock_OfAPackage_IsFreeAndHoldsTheEventIdsOfThePackage";

	private const string OWNER = "Contoso.Guard.Package";

	private const int FIRST_ID = 20800;

	private const int LAST_ID = 20809;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets the names of the package-seam scenarios.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> ScenarioNames => [.. FeatureVerbContractScenarios.PackageSeams.Select(static scenario => scenario.Name)];

	// The verbs written the wrong way, each with the scenario that must fail and a text of the message.
	private static readonly (string Scenario, Fault Fault, string Message)[] _brokenVerbs =
	[
		(LOG_BLOCK, Fault.BlockOverlapsACoreBlock, "is refused for the owner 'Contoso.Guard.Package'"),
		(LOG_BLOCK, Fault.EventIdLiesOutsideTheBlock, "lie outside its block 20800 to 20809"),
		(LOG_BLOCK, Fault.EventIdIsUsedTwice, "share an event id"),
		(LOG_BLOCK, Fault.BlockHasNoOwner, "does not name its owner"),
	];

	/// <summary>Gets the verbs written the wrong way, each with the scenario that must fail and what its message must say.</summary>
	/// <value>One row for each fault: the scenario, the fault and a text of the message.</value>
	public static TheoryData<string, string, string> BrokenVerbs
	{
		get
		{
			TheoryData<string, string, string> rows = [];
			foreach ((string scenario, Fault fault, string message) in _brokenVerbs)
			{
				rows.Add(scenario, fault.ToString(), message);
			}

			return rows;
		}
	}

	/// <summary>Gets the scenarios that read the kind of the seam before they check an Add or a Remove verb, each with the verb that the message names.</summary>
	/// <value>One row for each scenario that calls Add or Remove: its name and the verb.</value>
	public static TheoryData<string, string> CollectionScenarios
	{
		get
		{
			TheoryData<string, string> rows = [];
			rows.Add("Add_TheSameItemTwice_ChangesNothingTheSecondTime", "Add");
			rows.Add("Remove_OfAnAbsentItem_RecordsInformationNotAProblem", "Remove");
			rows.Add("ContainerVerb_FromAKeyedBuilder_RecordsInformation", "Add");
			rows.Add("Add_TheSameItemThroughItsOtherOverload_ChangesNothing", "Add");
			rows.Add("Add_TwoItems_AreInForceInTheOrderTheyWereAdded", "Add");
			rows.Add("Remove_OfAnItemInForce_DropsItsRegistrationsAndKeepsTheOthers", "Remove");
			return rows;
		}
	}

	private enum Fault
	{
		None,
		BlockOverlapsACoreBlock,
		EventIdLiesOutsideTheBlock,
		EventIdIsUsedTwice,
		BlockHasNoOwner,
	}

	/// <summary>
	/// Verifies that the package-seam scenarios have names that differ from each other and from the other scenarios, so that a name finds one scenario, and that each states its clause in a sentence.
	/// </summary>
	[Fact]
	public void PackageSeamScenarios_HaveUniqueNames_AndStateTheirClause()
	{
		// Arrange
		string[] names = [.. FeatureVerbContractScenarios.All.Concat(FeatureVerbContractScenarios.ContainerSeams).Concat(FeatureVerbContractScenarios.PackageSeams).Select(static scenario => scenario.Name)];

		// Assert
		_ = Assert.Single(FeatureVerbContractScenarios.PackageSeams);
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		Assert.All(FeatureVerbContractScenarios.PackageSeams, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
		Assert.All(FeatureVerbContractScenarios.PackageSeams, static scenario => Assert.Same(scenario, FeatureVerbContractScenarios.Find(scenario.Name)));
	}

	/// <summary>
	/// Verifies that a harness which lists no set that fits a package-seam scenario makes it not applicable, so sets that list no log block are skipped and not passed.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(ScenarioNames))]
	public async Task PackageSeamScenario_OnAHarnessWithoutSetsThatFitIt_IsNotApplicable(string scenario)
	{
		// Arrange
		SetsHarness harness = new([new() { Seam = FeatureSeams.GOVERNANCE, Scope = FeatureScope.Container, Keys = ["one", "two"] }]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		_ = Assert.IsType<ContractNotApplicableException>(failure);
	}

	/// <summary>
	/// Verifies that the package-seam scenarios pass on a set written the right way: a log block that is kept.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Theory]
	[MemberData(nameof(ScenarioNames))]
	public Task PackageSeamScenario_OnAPackageWrittenTheRightWay_Passes(string scenario) => FeatureVerbContractScenarios.Find(scenario).RunAsync(new SetsHarness([LogSet(Fault.None)]), Ct);

	/// <summary>
	/// Verifies that sets written the wrong way fail the scenario of the clause they break, and that the message starts with the name of the scenario: a log block that overlaps a block of the core, that holds an event id outside it or one id
	/// twice, or that has no owner.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="fault">The name of the fault.</param>
	/// <param name="message">A text the message must contain.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(BrokenVerbs))]
	public async Task Scenario_OnAPackageThatBreaksTheClause_FailsWithTheNameOfTheScenario(string scenario, string fault, string message)
	{
		// Arrange
		SetsHarness harness = new([LogSet(Enum.Parse<Fault>(fault))]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		ContractViolationException violation = Assert.IsType<ContractViolationException>(failure);
		Assert.StartsWith($"{scenario}: ", violation.Message, StringComparison.Ordinal);
		Assert.Contains(message, violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the kind that the catalog answers is the kind that the Add and Remove scenarios read, as the Use scenarios do: an exclusive seam that is changed with Add or Remove fails the scenario that reads it, by its name, and says that an
	/// exclusive seam is changed with Use.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="verb">The verb that the message names.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(CollectionScenarios))]
	public async Task Scenario_OnAnExclusiveSeamThatIsChangedWithAddOrRemove_FailsWithTheNameOfTheScenario(string scenario, string verb)
	{
		// Arrange
		SetsHarness harness = new([CollectionSetOnAnExclusiveSeam()]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		ContractViolationException violation = Assert.IsType<ContractViolationException>(failure);
		Assert.StartsWith($"{scenario}: ", violation.Message, StringComparison.Ordinal);
		Assert.Contains($"{verb} works on the items of a keyed, multiple or ordered seam, but the seam '{FeatureSeams.ACTOR_PROVIDER}' is Exclusive; an exclusive seam is changed with Use.", violation.Message, StringComparison.Ordinal);
	}

	// A set on an exclusive seam whose items are changed with Add and Remove, which is how a keyed, multiple or ordered seam is changed.
	private static FeatureVerbSet CollectionSetOnAnExclusiveSeam() => new()
	{
		Seam = FeatureSeams.ACTOR_PROVIDER,
		Scope = FeatureScope.Container,
		Owner = OWNER,
		Keys = ["actor-one", "actor-two"],
		Add = static (builder, key) => _ = FeatureOperations.Add(builder, OWNER, FeatureSeams.ACTOR_PROVIDER, key, FeatureScope.Container),
		AddOverload = static (builder, key) => _ = FeatureOperations.Add(builder, OWNER, FeatureSeams.ACTOR_PROVIDER, key, FeatureScope.Container),
		Remove = static (builder, key) => _ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.ACTOR_PROVIDER, key, FeatureScope.Container),
	};

	private static FeatureVerbSet LogSet(Fault fault) => new()
	{
		Seam = FeatureSeams.GOVERNANCE,
		Scope = FeatureScope.Container,
		Owner = fault == Fault.BlockHasNoOwner ? null : OWNER,
		Keys = ["log-one", "log-two"],
		LogBlock = fault == Fault.BlockOverlapsACoreBlock ? new LogEventRange("Overlap", LogEventBlocks.Core[0].First, LogEventBlocks.Core[0].Last) : new LogEventRange("Guard test package", FIRST_ID, LAST_ID),
		LogEventIds = fault switch
		{
			Fault.EventIdLiesOutsideTheBlock => [FIRST_ID, LAST_ID + 1],
			Fault.EventIdIsUsedTwice => [FIRST_ID, FIRST_ID],
			_ => [FIRST_ID, FIRST_ID + 1],
		},
	};

	private sealed class SetsHarness(IReadOnlyList<FeatureVerbSet> sets) : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } = sets;

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}
	}
}
