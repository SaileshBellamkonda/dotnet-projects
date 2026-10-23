// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the feature-verb contract suite itself: verbs that break one clause fail the scenario of that clause, with a message that starts with the name of the scenario, a harness that lists no verb makes every scenario not
/// applicable, and a harness that lists a verb on a seam of the wrong kind, or too few keys, is refused.
/// </summary>
/// <remarks>
/// The verbs that keep the contract are the reference verbs, which <see cref="AcmeFeatureVerbContractTests"/> runs. Here each fault replaces one verb of the reference sets with a verb written the wrong way, so a scenario that
/// passes on the reference verbs and fails on the broken ones is shown to check its clause.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureVerbContractSuiteTests
{
	private const string USE = "Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned";

	private const string ADD = "Add_TheSameItemTwice_ChangesNothingTheSecondTime";

	private const string REMOVE = "Remove_OfAnAbsentItem_RecordsInformationNotAProblem";

	private const string UPDATE = "Update_OfAnAbsentItem_RecordsAProblem";

	private const string DOMAINS = "Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone";

	private const string CONTAINER = "ContainerVerb_FromAKeyedBuilder_RecordsInformation";

	private enum Fault
	{
		UseKeepsThePreviousSelection,
		UseRecordsNothing,
		UseRecordsTheContainerForADomainSelection,
		UseKeepsWhatThePreviousSelectionOwned,
		UseRegistersNothing,
		AddRecordsAProblemTheSecondTime,
		AddReplacesTheItemTheSecondTime,
		AddRegistersTheItemAgain,
		AddRecordsTheItemAgain,
		RemoveOfAnAbsentItemIsAProblem,
		RemoveOfAnAbsentItemRecordsNothing,
		UpdateOfAnAbsentItemIsInformation,
		UpdateOfAnAbsentItemAddsTheItem,
		ContainerAddFromAKeyedBuilderIsSilent,
		ContainerAddFromAKeyedBuilderIsAProblem,
		ContainerUpdateFromAKeyedBuilderIsSilent,
		ContainerRemoveFromAKeyedBuilderIsSilent,
	}

	// What an Add that goes wrong does the second time: records a problem, records a replacement, registers something more, or records the item again.
	private enum SecondAdd
	{
		Problem,
		Replaced,
		Registers,
		Records,
	}

	// A verb broken in one place: the scenario that must fail, the name of the fault, and what the message must say. A verb that records nothing leaves a catalog that is empty (AddNetTiller creates the log), so those rows name what is missing from it.
	private static readonly (string Scenario, Fault Fault, string Message)[] _failures =
	[
		(USE, Fault.UseKeepsThePreviousSelection, "but only 'acme-telnet' may be in force: a selection replaces the previous one."),
		(USE, Fault.UseRecordsNothing, "the items in force are [], but only 'acme-telnet' may be in force: a selection replaces the previous one."),
		(USE, Fault.UseRecordsTheContainerForADomainSelection, "but only 'acme-telnet' may be in force: a selection replaces the previous one."),
		(USE, Fault.UseKeepsWhatThePreviousSelectionOwned, "still holds what the previous selection 'acme-ssh' owns"),
		(USE, Fault.UseRegistersNothing, "holds nothing that 'acme-telnet' owns"),
		(ADD, Fault.AddRecordsAProblemTheSecondTime, "a second time recorded a problem on the seam 'governance'"),
		(ADD, Fault.AddReplacesTheItemTheSecondTime, "a second time changed what is in force on the seam 'governance'"),
		(ADD, Fault.AddRegistersTheItemAgain, "a second time changed the service registrations on the seam 'governance'"),
		(ADD, Fault.AddRecordsTheItemAgain, "a second time added 1 record(s) about the item to the history of the seam 'governance'"),
		(REMOVE, Fault.RemoveOfAnAbsentItemIsAProblem, "recorded a problem on the seam 'governance'; removing an absent item is information"),
		(REMOVE, Fault.RemoveOfAnAbsentItemRecordsNothing, "recorded no information finding about it on the seam 'governance'"),
		(UPDATE, Fault.UpdateOfAnAbsentItemIsInformation, "recorded no problem about it on the seam 'session-protocol'"),
		(UPDATE, Fault.UpdateOfAnAbsentItemAddsTheItem, "put [Added acme-ssh] in force on the seam 'session-protocol'"),
		(DOMAINS, Fault.UseRecordsTheContainerForADomainSelection, "is in force in the domain 'domain-a' on the seam 'session-protocol': a selection of one domain must stay in that domain."),
		(DOMAINS, Fault.UseKeepsWhatThePreviousSelectionOwned, "still holds what 'acme-ssh' owns in that domain"),
		(CONTAINER, Fault.ContainerAddFromAKeyedBuilderIsSilent, "recorded no information finding for that domain on the seam 'governance'"),
		(CONTAINER, Fault.ContainerAddFromAKeyedBuilderIsAProblem, "recorded a problem on the seam 'governance'; a container verb called from a keyed builder is information."),
		(CONTAINER, Fault.ContainerUpdateFromAKeyedBuilderIsSilent, "Update('acme-approval') from the builder of the domain 'domain-a' recorded no information finding"),
		(CONTAINER, Fault.ContainerRemoveFromAKeyedBuilderIsSilent, "Remove('acme-approval') from the builder of the domain 'domain-a' recorded no information finding"),
	];

	/// <summary>Gets the failing examples: the scenario that must fail and the name of the fault.</summary>
	/// <value>One row for each example.</value>
	public static TheoryData<string, string, string> Failures
	{
		get
		{
			TheoryData<string, string, string> rows = [];
			foreach ((string scenario, Fault fault, string message) in _failures)
			{
				rows.Add(scenario, fault.ToString(), message);
			}

			return rows;
		}
	}

	/// <summary>Gets the scenarios of the suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios => [.. FeatureVerbContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static Action<INetTillerBuilder, string> Records(string seam, FeatureAction action, FeatureScope scope) =>
		(builder, key) => builder.RecordFeature(seam, key, action, scope, AcmeFeatureVerbs.OWNER);

	private static Action<INetTillerBuilder, string> Finds(string seam, FeatureSeverity severity) =>
		(builder, key) => builder.RecordFinding(seam, key, severity, "A finding.", AcmeFeatureVerbs.OWNER);

	// An Add that is right the first time and wrong every time after, with the fault that the second call has.
	private static Action<INetTillerBuilder, string> AddThatGoesWrongTheSecondTime(FeatureVerbSet set, SecondAdd second)
	{
		HashSet<(IServiceCollection Services, string? Domain, string Key)> seen = [];
		return (builder, key) =>
		{
			if (seen.Add((builder.Services, builder.Name, key)))
			{
				_ = builder.RecordFeature(set.Seam, key, FeatureAction.Added, set.Scope, AcmeFeatureVerbs.OWNER);
				return;
			}

			switch (second)
			{
				case SecondAdd.Problem:
					_ = builder.RecordFinding(set.Seam, key, FeatureSeverity.Problem, "The item is there already.", AcmeFeatureVerbs.OWNER);
					break;
				case SecondAdd.Replaced:
					_ = builder.RecordFeature(set.Seam, key, FeatureAction.Replaced, set.Scope, AcmeFeatureVerbs.OWNER);
					break;
				case SecondAdd.Registers:
					_ = builder.Services.AddSingleton(new Leftover());
					break;
				default:
					_ = builder.RecordFeature(set.Seam, key, FeatureAction.Added, set.Scope, AcmeFeatureVerbs.OWNER);
					break;
			}
		};
	}

	// A Use that records the selection the right way but drops nothing: the item is registered with the reference primitive that adds, so the registrations of the previous selection stay.
	private static Action<INetTillerBuilder, string> UseThatDropsNothing(FeatureVerbSet set) =>
		(builder, key) =>
		{
			AcmeSeam.Add(builder, AcmeFeatureVerbs.OWNER, set.Seam, set.Scope, key);
			_ = builder.RecordFeature(set.Seam, key, FeatureAction.Selected, set.Scope, AcmeFeatureVerbs.OWNER);
		};

	private static FeatureVerbSet Break(FeatureVerbSet set, Fault fault) => fault switch
	{
		Fault.UseKeepsThePreviousSelection when set.Use is not null => set with { Use = Records(set.Seam, FeatureAction.Added, set.Scope) },
		Fault.UseRecordsNothing when set.Use is not null => set with { Use = static (_, _) => { } },
		Fault.UseRecordsTheContainerForADomainSelection when set.Use is not null && set.Scope == FeatureScope.Domain => set with { Use = Records(set.Seam, FeatureAction.Selected, FeatureScope.Container) },
		Fault.UseKeepsWhatThePreviousSelectionOwned when set.Use is not null && set.Owns is not null => set with { Use = UseThatDropsNothing(set) },
		Fault.UseRegistersNothing when set.Use is not null && set.Owns is not null => set with { Use = Records(set.Seam, FeatureAction.Selected, set.Scope) },
		Fault.AddRecordsAProblemTheSecondTime when set.Add is not null => set with { Add = AddThatGoesWrongTheSecondTime(set, SecondAdd.Problem) },
		Fault.AddReplacesTheItemTheSecondTime when set.Add is not null => set with { Add = AddThatGoesWrongTheSecondTime(set, SecondAdd.Replaced) },
		Fault.AddRegistersTheItemAgain when set.Add is not null => set with { Add = AddThatGoesWrongTheSecondTime(set, SecondAdd.Registers) },
		Fault.AddRecordsTheItemAgain when set.Add is not null => set with { Add = AddThatGoesWrongTheSecondTime(set, SecondAdd.Records) },
		Fault.RemoveOfAnAbsentItemIsAProblem when set.Remove is not null => set with { Remove = Finds(set.Seam, FeatureSeverity.Problem) },
		Fault.RemoveOfAnAbsentItemRecordsNothing when set.Remove is not null => set with { Remove = static (_, _) => { } },
		Fault.UpdateOfAnAbsentItemIsInformation when set.Update is not null => set with { Update = Finds(set.Seam, FeatureSeverity.Information) },
		Fault.UpdateOfAnAbsentItemAddsTheItem when set.Update is not null => set with
		{
			Update = (builder, key) =>
			{
				_ = builder.RecordFinding(set.Seam, key, FeatureSeverity.Problem, "There was nothing to update.", AcmeFeatureVerbs.OWNER);
				_ = builder.RecordFeature(set.Seam, key, FeatureAction.Added, set.Scope, AcmeFeatureVerbs.OWNER);
			},
		},
		Fault.ContainerAddFromAKeyedBuilderIsSilent when set.Add is not null && set.Scope == FeatureScope.Container => set with { Add = Records(set.Seam, FeatureAction.Added, FeatureScope.Container) },
		Fault.ContainerAddFromAKeyedBuilderIsAProblem when set.Add is not null && set.Scope == FeatureScope.Container => set with
		{
			Add = (builder, key) =>
			{
				_ = builder.RecordFeature(set.Seam, key, FeatureAction.Added, FeatureScope.Container, AcmeFeatureVerbs.OWNER);
				if (builder.Name is not null)
				{
					_ = builder.RecordFinding(set.Seam, key, FeatureSeverity.Information, "The call applies to every domain.", AcmeFeatureVerbs.OWNER);
					_ = builder.RecordFinding(set.Seam, key, FeatureSeverity.Problem, "The call applies to every domain.", AcmeFeatureVerbs.OWNER);
				}
			},
		},
		Fault.ContainerUpdateFromAKeyedBuilderIsSilent when set.Update is not null && set.Scope == FeatureScope.Container => set with { Update = Records(set.Seam, FeatureAction.Updated, FeatureScope.Container) },
		Fault.ContainerRemoveFromAKeyedBuilderIsSilent when set.Remove is not null && set.Scope == FeatureScope.Container => set with { Remove = Records(set.Seam, FeatureAction.Removed, FeatureScope.Container) },
		_ => set,
	};

	private static FeatureVerbSet Reference(string seam) => AcmeFeatureVerbHarness.ReferenceSets.Single(set => set.Seam == seam);

	#region Verbs that break one clause

	/// <summary>
	/// Verifies that a verb written the wrong way fails the scenario of the clause it breaks, and that the message starts with the name of the scenario and says what was wrong.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="fault">The name of the fault.</param>
	/// <param name="message">A text the message must contain.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Failures))]
	public async Task Scenario_OnAVerbThatBreaksTheClause_FailsWithTheNameOfTheScenario(string scenario, string fault, string message)
	{
		// Arrange
		BrokenHarness harness = new(Enum.Parse<Fault>(fault));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		ContractViolationException violation = Assert.IsType<ContractViolationException>(failure);
		Assert.StartsWith($"{scenario}: ", violation.Message, StringComparison.Ordinal);
		Assert.Contains(message, violation.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Harnesses that cannot be exercised or are declared wrongly

	/// <summary>
	/// Verifies that a harness which lists no verb set makes every scenario not applicable, so a package that has none of the verbs is skipped and not passed.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnAHarnessWithoutVerbs_IsNotApplicable(string scenario)
	{
		// Arrange
		SetsHarness harness = new([]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		_ = Assert.IsType<ContractNotApplicableException>(failure);
	}

	/// <summary>
	/// Verifies that a Use verb listed on a seam that holds a collection is refused: Use belongs to the exclusive seams.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task Use_ListedOnACollectionSeam_IsAViolation()
	{
		// Arrange
		SetsHarness harness = new([Reference(FeatureSeams.GOVERNANCE) with { Use = Reference(FeatureSeams.LEASE_COORDINATOR).Use }]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(USE).RunAsync(harness, Ct));

		// Assert
		ContractViolationException violation = Assert.IsType<ContractViolationException>(failure);
		Assert.Contains("Use selects the item of an exclusive seam, but the seam 'governance' is Multi", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an Add verb listed on an exclusive seam is refused: an exclusive seam is changed with Use.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task Add_ListedOnAnExclusiveSeam_IsAViolation()
	{
		// Arrange
		SetsHarness harness = new([Reference(FeatureSeams.LEASE_COORDINATOR) with { Add = Reference(FeatureSeams.GOVERNANCE).Add }]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(ADD).RunAsync(harness, Ct));

		// Assert
		ContractViolationException violation = Assert.IsType<ContractViolationException>(failure);
		Assert.Contains("Add works on the items of a keyed, multiple or ordered seam, but the seam 'lease-coordinator' is Exclusive", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a set with fewer than two keys is refused, because the scenarios that need a second item cannot invent one.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task Scenario_OnASetWithOneKey_IsAViolation()
	{
		// Arrange
		SetsHarness harness = new([Reference(FeatureSeams.GOVERNANCE) with { Keys = ["acme-policy"] }]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(REMOVE).RunAsync(harness, Ct));

		// Assert
		ContractViolationException violation = Assert.IsType<ContractViolationException>(failure);
		Assert.Contains("lists 1 key(s); the scenarios need two.", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that two keys which differ only in case are refused as one item.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task Scenario_OnASetWhoseKeysDifferOnlyInCase_IsAViolation()
	{
		// Arrange
		SetsHarness harness = new([Reference(FeatureSeams.GOVERNANCE) with { Keys = ["acme-policy", "ACME-POLICY"] }]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(REMOVE).RunAsync(harness, Ct));

		// Assert
		ContractViolationException violation = Assert.IsType<ContractViolationException>(failure);
		Assert.Contains("lists the key 'acme-policy' twice", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a harness which cannot read the catalog is reported with the reason it gave, so that a failure of the container the harness builds is not taken for a verb that records nothing.
	/// </summary>
	[Fact]
	public async Task Scenario_OnAHarnessThatCannotReadTheCatalog_NamesTheCauseInTheMessage()
	{
		// Arrange
		const string CAUSE = "The container could not be built.";
		UnreadableHarness harness = new(CAUSE);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(REMOVE).RunAsync(harness, Ct));

		// Assert
		ContractViolationException violation = Assert.IsType<ContractViolationException>(failure);
		Assert.Contains("The feature catalog could not be read after the verbs of the seam 'governance' ran", violation.Message, StringComparison.Ordinal);
		Assert.Contains(CAUSE, violation.Message, StringComparison.Ordinal);
		Assert.Equal(CAUSE, Assert.IsType<InvalidOperationException>(violation.GetBaseException()).Message);
	}

	/// <summary>
	/// Verifies that a scenario finds no scenario by a name that does not exist.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownName_Throws()
	{
		// Arrange
		const string NAME = "No_SuchScenario_Exists";

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => FeatureVerbContractScenarios.Find(NAME));

		// Assert
		Assert.Contains(NAME, failure.Message, StringComparison.Ordinal);
	}

	#endregion

	private sealed class BrokenHarness(Fault fault) : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } = [.. AcmeFeatureVerbHarness.ReferenceSets.Select(set => Break(set, fault))];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services) => AcmeFeatureVerbs.CatalogOf(services);
	}

	private sealed class UnreadableHarness(string cause) : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } = [Reference(FeatureSeams.GOVERNANCE)];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services) => throw new InvalidOperationException(cause);
	}

	// A registration that no item owns: what an Add that registers on every call leaves in the service collection.
	private sealed class Leftover;

	private sealed class SetsHarness(IReadOnlyList<FeatureVerbSet> sets) : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } = sets;

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services) => AcmeFeatureVerbs.CatalogOf(services);
	}
}
