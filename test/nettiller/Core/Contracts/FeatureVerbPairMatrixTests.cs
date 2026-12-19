// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// The feature-verb contract, run for the pairs of verbs of NetTiller.Core against fourteen scenarios: the six of <see cref="FeatureVerbContractScenarios.All"/>, the six of <see cref="FeatureVerbContractScenarios.ContainerSeams"/>,
/// the one of <see cref="FeatureVerbContractScenarios.ScopeOpeners"/> and the one of <see cref="FeatureVerbContractScenarios.DomainItems"/>. A pair is held to every clause that its verbs fit, and the clauses that they do not fit
/// are shown to be reported as not applicable, so a pair cannot lose a verb, or gain one, without a test saying so.
/// </summary>
/// <remarks>
/// <para>
/// What runs is the twenty-seven pairs of the table: the items of the governance scope (audit sinks, approval hooks, command policies, operation filters), of the configuration-rule scope (volatile-line, secret-line, stateful
/// secret-line and family volatile-line rules, the switches of a family by name and by prefix), of the state scope (state and inventory sources), of the observability scope (transcript sinks), of the capability scope, the flat verbs of
/// the structured parsers, the failure classifiers and the secret decoders, the selections of the credential provider, the device type detector, the session factory and the output parser, and the drivers scope (drivers, groups,
/// aliases, file-transfer command sets, platform extensions and detection signatures). The package scenario (a log block) is not in this matrix: <see cref="FeatureVerbContractScenarios.PackageSeams"/>
/// is run by the tests of the built-ins.
/// </para>
/// <para>
/// The table of what applies is written out as literals: for each pair, the scenarios that its verbs fit. The test of a cell expects the scenario to pass when the table lists it and to be reported as not applicable when it does not, so
/// a scenario that starts to fit a pair (a verb that was added) fails the cell until the table says so, and a pair that stops fitting one fails it too.
/// </para>
/// <para>
/// Everything that is not run is in one literal list of omissions, each with its reason, and a test pins the list: a cell or a verb cannot drop out of the matrix without the list saying so. Three cells of the output parser run as
/// expected red cells that assert the message they fail with today, because <c>UseOutputParser</c> records nothing in the feature log; when the core records it, those cells start to pass, fail as red cells, and move into the table.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureVerbPairMatrixTests
{
	private const string USE = "Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned";

	private const string ADD = "Add_TheSameItemTwice_ChangesNothingTheSecondTime";

	private const string REMOVE = "Remove_OfAnAbsentItem_RecordsInformationNotAProblem";

	private const string UPDATE = "Update_OfAnAbsentItem_RecordsAProblem";

	private const string DOMAINS = "Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone";

	private const string KEYED = "ContainerVerb_FromAKeyedBuilder_RecordsInformation";

	private const string OVERLOAD = "Add_TheSameItemThroughItsOtherOverload_ChangesNothing";

	private const string ORDER = "Add_TwoItems_AreInForceInTheOrderTheyWereAdded";

	private const string IN_FORCE = "Remove_OfAnItemInForce_DropsItsRegistrationsAndKeepsTheOthers";

	private const string OWNER = "Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding";

	private const string OPENER = "Configure_WithAnEmptyCallback_LeavesTheFeatureLogUnchanged";

	private const string DOMAIN_ITEMS = "Add_AndRemove_InOneDomain_LeaveTheDefaultAndTheOtherDomainsAlone";

	private const string ALL_SCENARIOS = "*";

	private const string PASSES = "passes";

	private const string NOT_APPLICABLE = "not applicable";

	// For each pair of verbs, the scenarios that its verbs fit and that pass; every other scenario is reported as not applicable, except the cells of the omission list.
	private static readonly (string Pair, string[] Scenarios)[] _passes =
	[
		("audit-sink", [ADD, REMOVE, KEYED, OVERLOAD, ORDER, IN_FORCE, OWNER, OPENER]),
		("approval-hook", [ADD, REMOVE, KEYED, OVERLOAD, ORDER, IN_FORCE, OWNER, OPENER]),
		("command-policy", [ADD, REMOVE, KEYED, OVERLOAD, ORDER, IN_FORCE, OWNER, OPENER]),
		("operation-filter", [ADD, REMOVE, KEYED, ORDER, IN_FORCE, OWNER, OPENER]),
		("volatile-line", [ADD, REMOVE, KEYED, ORDER, IN_FORCE, OWNER, OPENER]),
		("secret-line", [ADD, REMOVE, KEYED, ORDER, IN_FORCE, OWNER, OPENER]),
		("stateful-secret-line", [ADD, REMOVE, KEYED, ORDER, IN_FORCE, OWNER, OPENER]),
		("family-volatile-line", [ADD, REMOVE, KEYED, ORDER, IN_FORCE, OWNER, OPENER]),
		("family-name", [ADD, KEYED, ORDER, OWNER, OPENER]),
		("family-prefix", [ADD, KEYED, ORDER, OWNER, OPENER]),
		("state-source", [ADD, REMOVE, UPDATE, KEYED, ORDER, IN_FORCE, OWNER, OPENER]),
		("inventory-source", [ADD, REMOVE, KEYED, ORDER, IN_FORCE, OWNER, OPENER]),
		("transcript-sink", [ADD, REMOVE, OVERLOAD, ORDER, IN_FORCE, OWNER, OPENER, DOMAIN_ITEMS]),
		("capability-provider", [ADD, KEYED, ORDER, OWNER, OPENER]),
		("structured-parser", [ADD, REMOVE, ORDER, IN_FORCE, OWNER, DOMAIN_ITEMS]),
		("credential-provider", [USE, DOMAINS, OWNER]),
		("device-type-detector", [USE, DOMAINS, OWNER]),
		("session-factory", [USE, DOMAINS, OWNER]),
		("failure-classifier", [ADD, REMOVE, UPDATE, KEYED, ORDER, IN_FORCE, OWNER]),
		("secret-decoder", [ADD, ORDER, OWNER]),
		("output-parser", []),
		("driver", [ADD, REMOVE, UPDATE, KEYED, ORDER, IN_FORCE, OWNER, OPENER]),
		("driver-group", [REMOVE]),
		("alias", [ADD, REMOVE, KEYED, ORDER, IN_FORCE, OWNER, OPENER]),
		("command-set", [ADD, REMOVE, KEYED, ORDER, IN_FORCE, OWNER, OPENER]),
		("extension", [ADD, REMOVE, UPDATE, KEYED, ORDER, IN_FORCE, OWNER, OPENER]),
		("signature", [ADD, REMOVE, KEYED, ORDER, IN_FORCE, OWNER, OPENER]),
		("endpoint-protocol", [ADD, REMOVE, UPDATE, ORDER, IN_FORCE, OWNER, DOMAIN_ITEMS]),
	];

	// The cells that run as expected red cells: a pair, a scenario, and a text that the failure message contains today. The genuine gap of the core is here.
	private static readonly (string Pair, string Scenario, string Message)[] _knownRed =
	[
		("output-parser", USE, "the items in force are [], but only 'SecondOutputParser' may be in force"),
		("output-parser", DOMAINS, "'FirstOutputParser', selected in the domain 'domain-a', is not in force there"),
		("output-parser", OWNER, "wrote no record and no finding about 'FirstOutputParser' or 'SecondOutputParser'"),
	];

	// The one list of what the matrix does not run, each with the reason. A subject is a pair of the table (a cell, named by its scenario) or a verb that has no pair (every scenario, written as an asterisk). The REMOVE and IN_FORCE
	// cells of the secret decoder and the OVERLOAD cell of the inventory source are silently not applicable because their sets have no Remove or overload verb: a new Remove verb must be added to the set of its pair, and the cells then run.
	private static readonly (string Subject, string Scenario, string Reason)[] _omissions =
	[
		("secret-decoder", KEYED, "documented behaviour that the set model cannot express: a decoder added through a keyed builder serves that domain only, so the verb is of the whole container from the default builder and of the domain from a keyed one, and a set has one scope"),
		("secret-decoder", OVERLOAD, "documented behaviour: a type and an instance have distinct identities (by type, by reference), so the second overload adds another item and not the same one"),
		("secret-decoder", REMOVE, "removal is by scheme and the log names a decoder by its type, so the pair has no remover; the removal by scheme has a set of its own in ScopeVerbContractTests"),
		("secret-decoder", IN_FORCE, "removal is by scheme and the log names a decoder by its type, so the pair has no remover; the removal by scheme has a set of its own in ScopeVerbContractTests"),
		("inventory-source", OVERLOAD, "documented behaviour: a source added by type is keyed by its type and one added as an instance by its Name, so the second overload adds another item and not the same one"),
		("output-parser", USE, "expected red: UseOutputParser records nothing in the feature log (a gap of the core), so the cell asserts the message it fails with today"),
		("output-parser", DOMAINS, "expected red: UseOutputParser records nothing in the feature log (a gap of the core), so the cell asserts the message it fails with today"),
		("output-parser", OWNER, "expected red: UseOutputParser records nothing in the feature log (a gap of the core), so the cell asserts the message it fails with today"),
		("actor-provider", ALL_SCENARIOS, "has a harness of its own with the scenarios it fits: UseActorProviderTests and CoreSeamVerbContractTests"),
		("session-write-gate", ALL_SCENARIOS, "has a harness of its own with the scenarios it fits: SessionWriteGateTests.Verbs and CoreSeamVerbContractTests"),
		("connection-guard", ALL_SCENARIOS, "has a harness of its own with the scenarios it fits: ConnectionGuardTests.Verbs and CoreSeamVerbContractTests"),
		("lease-coordinator-and-store", ALL_SCENARIOS, "UseLeaseCoordinator, UseLeaseStore and UseInProcessLeases share one exclusive seam and have harnesses of their own: UseLeaseCoordinatorTests, UseLeaseStoreTests and LeaseStoreVerbContractTests"),
		("custom-protocol", ALL_SCENARIOS, "UseCustomProtocol and UpdateCustomProtocol have a harness of their own: SessionProtocolContractTests"),
		("remove-driver", ALL_SCENARIOS, "the extension RemoveDriver records the same removal as the removal of a driver by its owner, which the driver pair runs with the owner of the tests"),
		("remove-secret-decoder", ALL_SCENARIOS, "removal of a decoder by its scheme has a set of its own in ScopeVerbContractTests"),
		("remove-defaults", ALL_SCENARIOS, "RemoveDefaults takes out default groups of NetTiller.Core and no item of a pair: DefaultLeaseGroupTests, DefaultSetTests and DefaultGroupCatalogTests cover it"),
		("package-seams", ALL_SCENARIOS, "a log block is the package scenario, which BuiltInPackageSeamTests runs on the built-ins"),
		("command-policy-callback", ALL_SCENARIOS, "AddCommandPolicy with a callback registers the reference policy under one fixed key whatever the callback holds, so it has no second item"),
		("built-in-rule-sets", ALL_SCENARIOS, "AddBuiltInVolatileLineRules and its removal are one item, so they have no second item"),
		("session-pool-and-parse-limits", ALL_SCENARIOS, "UpdateSessionPool and UpdateStructuredParseLimits update a built-in that is always in force, so an update of an absent item cannot apply and there is no second item"),
		("file-transcript-sink", ALL_SCENARIOS, "AddFileTranscriptSink and RemoveFileTranscriptSink are one item, so they have no second item"),
		("configuration-inventory-source", ALL_SCENARIOS, "AddConfigurationInventorySource is one item, so it has no second item"),
		("signature-detector", ALL_SCENARIOS, "UseSignatureDetector selects the built-in signature detector on the seam of UseDeviceTypeDetector with the same rules, and the pair of that verb runs the selection scenarios on two detector types, so the built-in is one more detector for those scenarios and adds no clause of its own"),
		("require-feature", ALL_SCENARIOS, "RequireFeature states a requirement that is checked when the options are validated: a validation helper that registers nothing and records nothing in the history, not an item verb"),
		("decorators", ALL_SCENARIOS, "NetTiller.Core has no verb of the decorators scope (a package brings them), so no pair has an item to add and the opener ConfigureDecorators is exercised by no pair"),
		("service-collection-verbs", ALL_SCENARIOS, "AddStoreBackedCoordinator extends the service collection, not a builder, and records no feature"),
		("add-pack", ALL_SCENARIOS, "AddPack is a verb of ITemplatesBuilder, which an engine implements and NetTiller.Core has none, so the core has no pair for it and no engine that implements the four verbs is referenced by this project (its TestTemplatesBuilder double does nothing for update and remove): the template scenarios of FeatureVerbContractScenarios.TemplateVerbs run on the TextExtract engine in TemplateVerbContractTests of NetTiller.Templates.TextExtract.Tests"),
		("remove-pack", ALL_SCENARIOS, "RemovePack is a verb of ITemplatesBuilder, which an engine implements and NetTiller.Core has none, so the core has no pair for it and no engine that implements the four verbs is referenced by this project (its TestTemplatesBuilder double does nothing for update and remove): the template scenarios of FeatureVerbContractScenarios.TemplateVerbs run on the TextExtract engine in TemplateVerbContractTests of NetTiller.Templates.TextExtract.Tests"),
		("update-template", ALL_SCENARIOS, "UpdateTemplate is a verb of ITemplatesBuilder, which an engine implements and NetTiller.Core has none, so the core has no pair for it and no engine that implements the four verbs is referenced by this project (its TestTemplatesBuilder double does nothing for update and remove): the template scenarios of FeatureVerbContractScenarios.TemplateVerbs run on the TextExtract engine in TemplateVerbContractTests of NetTiller.Templates.TextExtract.Tests"),
		("remove-template", ALL_SCENARIOS, "RemoveTemplate is a verb of ITemplatesBuilder, which an engine implements and NetTiller.Core has none, so the core has no pair for it and no engine that implements the four verbs is referenced by this project (its TestTemplatesBuilder double does nothing for update and remove): the template scenarios of FeatureVerbContractScenarios.TemplateVerbs run on the TextExtract engine in TemplateVerbContractTests of NetTiller.Templates.TextExtract.Tests"),
	];

	/// <summary>Gets the cells of the matrix that are run as passing or not applicable: a pair, a scenario, and what the cell expects.</summary>
	/// <value>One row for each pair and each scenario of the four lists, except the cells of the omission list.</value>
	public static TheoryData<string, string, string> Cells
	{
		get
		{
			TheoryData<string, string, string> rows = [];
			foreach ((string pair, string[] scenarios) in _passes)
			{
				foreach (ContractScenario<IFeatureVerbContractHarness> scenario in RunScenarios())
				{
					if (!_omissions.Any(omission => omission.Subject == pair && omission.Scenario == scenario.Name))
					{
						rows.Add(pair, scenario.Name, scenarios.Contains(scenario.Name, StringComparer.Ordinal) ? PASSES : NOT_APPLICABLE);
					}
				}
			}

			return rows;
		}
	}

	/// <summary>Gets the cells that run as expected red cells: a pair, a scenario, and a text of the failure message.</summary>
	/// <value>One row for each known gap of the core.</value>
	public static TheoryData<string, string, string> KnownRedCells
	{
		get
		{
			TheoryData<string, string, string> rows = [];
			foreach ((string pair, string scenario, string message) in _knownRed)
			{
				rows.Add(pair, scenario, message);
			}

			return rows;
		}
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a scenario of the contract passes for a pair of verbs that its verbs fit and is reported as not applicable for a pair that they do not fit.
	/// </summary>
	/// <param name="pair">The pair of verbs.</param>
	/// <param name="scenario">The name of the scenario.</param>
	/// <param name="expected">What the table says: that the scenario passes or that it is not applicable.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Cells))]
	public async Task Scenario_OnAPairOfVerbs_PassesOrIsNotApplicableAsTheTableSays(string pair, string scenario, string expected)
	{
		// Arrange
		PairHarness harness = new(pair);

		// Act
		Exception? outcome = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		if (expected == PASSES)
		{
			Assert.Null(outcome);
		}
		else
		{
			_ = Assert.IsType<ContractNotApplicableException>(outcome);
		}
	}

	/// <summary>
	/// Verifies that a cell of a known gap of the core fails with the message that it fails with today. When the core is fixed the cell passes and this test fails, which moves the cell into the table.
	/// </summary>
	/// <param name="pair">The pair of verbs.</param>
	/// <param name="scenario">The name of the scenario.</param>
	/// <param name="message">A text that the failure message contains.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(KnownRedCells))]
	public async Task Scenario_OnAPairWithAKnownGap_FailsWithTheMessageItFailsWithToday(string pair, string scenario, string message)
	{
		// Arrange
		PairHarness harness = new(pair);

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(message, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the pairs by a fixed list, in the order of the scope builders, so that a pair cannot be dropped from the table or from the verbs that build the sets without a test failing.
	/// </summary>
	[Fact]
	public void Pairs_AreTheTwentyEightOfTheCoreVerbs_AndTheTableListsEachOnce()
	{
		// Arrange
		string[] pairs =
		[
			"audit-sink",
			"approval-hook",
			"command-policy",
			"operation-filter",
			"volatile-line",
			"secret-line",
			"stateful-secret-line",
			"family-volatile-line",
			"family-name",
			"family-prefix",
			"state-source",
			"inventory-source",
			"transcript-sink",
			"capability-provider",
			"structured-parser",
			"credential-provider",
			"device-type-detector",
			"session-factory",
			"failure-classifier",
			"secret-decoder",
			"output-parser",
			"driver",
			"driver-group",
			"alias",
			"command-set",
			"extension",
			"signature",
			"endpoint-protocol",
		];

		// Assert
		Assert.Equal(pairs, FeatureVerbPairs.Names);
		Assert.Equal(pairs, _passes.Select(static row => row.Pair));
	}

	/// <summary>
	/// Verifies the list of omissions by a fixed list, with each reason, so that a cell or a verb cannot leave the matrix, and a reason cannot change, without a test failing. The reasons that call a cell documented behaviour rest
	/// on the XML documentation of the verbs: the remarks of <c>AddSecretDecoder</c> (a keyed builder registers for its own domain only; two instances of one type are both registered, unlike a type) and of
	/// <c>AddInventorySource</c> (two instances of one type are both registered, unlike a type).
	/// </summary>
	[Fact]
	public void Omissions_AreTheListedCellsAndVerbs_WithTheirReasons()
	{
		// Arrange
		(string, string, string)[] expected =
		[
			("secret-decoder", KEYED, "documented behaviour that the set model cannot express: a decoder added through a keyed builder serves that domain only, so the verb is of the whole container from the default builder and of the domain from a keyed one, and a set has one scope"),
			("secret-decoder", OVERLOAD, "documented behaviour: a type and an instance have distinct identities (by type, by reference), so the second overload adds another item and not the same one"),
			("secret-decoder", REMOVE, "removal is by scheme and the log names a decoder by its type, so the pair has no remover; the removal by scheme has a set of its own in ScopeVerbContractTests"),
			("secret-decoder", IN_FORCE, "removal is by scheme and the log names a decoder by its type, so the pair has no remover; the removal by scheme has a set of its own in ScopeVerbContractTests"),
			("inventory-source", OVERLOAD, "documented behaviour: a source added by type is keyed by its type and one added as an instance by its Name, so the second overload adds another item and not the same one"),
			("output-parser", USE, "expected red: UseOutputParser records nothing in the feature log (a gap of the core), so the cell asserts the message it fails with today"),
			("output-parser", DOMAINS, "expected red: UseOutputParser records nothing in the feature log (a gap of the core), so the cell asserts the message it fails with today"),
			("output-parser", OWNER, "expected red: UseOutputParser records nothing in the feature log (a gap of the core), so the cell asserts the message it fails with today"),
			("actor-provider", "*", "has a harness of its own with the scenarios it fits: UseActorProviderTests and CoreSeamVerbContractTests"),
			("session-write-gate", "*", "has a harness of its own with the scenarios it fits: SessionWriteGateTests.Verbs and CoreSeamVerbContractTests"),
			("connection-guard", "*", "has a harness of its own with the scenarios it fits: ConnectionGuardTests.Verbs and CoreSeamVerbContractTests"),
			("lease-coordinator-and-store", "*", "UseLeaseCoordinator, UseLeaseStore and UseInProcessLeases share one exclusive seam and have harnesses of their own: UseLeaseCoordinatorTests, UseLeaseStoreTests and LeaseStoreVerbContractTests"),
			("custom-protocol", "*", "UseCustomProtocol and UpdateCustomProtocol have a harness of their own: SessionProtocolContractTests"),
			("remove-driver", "*", "the extension RemoveDriver records the same removal as the removal of a driver by its owner, which the driver pair runs with the owner of the tests"),
			("remove-secret-decoder", "*", "removal of a decoder by its scheme has a set of its own in ScopeVerbContractTests"),
			("remove-defaults", "*", "RemoveDefaults takes out default groups of NetTiller.Core and no item of a pair: DefaultLeaseGroupTests, DefaultSetTests and DefaultGroupCatalogTests cover it"),
			("package-seams", "*", "a log block is the package scenario, which BuiltInPackageSeamTests runs on the built-ins"),
			("command-policy-callback", "*", "AddCommandPolicy with a callback registers the reference policy under one fixed key whatever the callback holds, so it has no second item"),
			("built-in-rule-sets", "*", "AddBuiltInVolatileLineRules and its removal are one item, so they have no second item"),
			("session-pool-and-parse-limits", "*", "UpdateSessionPool and UpdateStructuredParseLimits update a built-in that is always in force, so an update of an absent item cannot apply and there is no second item"),
			("file-transcript-sink", "*", "AddFileTranscriptSink and RemoveFileTranscriptSink are one item, so they have no second item"),
			("configuration-inventory-source", "*", "AddConfigurationInventorySource is one item, so it has no second item"),
			("signature-detector", "*", "UseSignatureDetector selects the built-in signature detector on the seam of UseDeviceTypeDetector with the same rules, and the pair of that verb runs the selection scenarios on two detector types, so the built-in is one more detector for those scenarios and adds no clause of its own"),
			("require-feature", "*", "RequireFeature states a requirement that is checked when the options are validated: a validation helper that registers nothing and records nothing in the history, not an item verb"),
			("decorators", "*", "NetTiller.Core has no verb of the decorators scope (a package brings them), so no pair has an item to add and the opener ConfigureDecorators is exercised by no pair"),
			("service-collection-verbs", "*", "AddStoreBackedCoordinator extends the service collection, not a builder, and records no feature"),
			("add-pack", "*", "AddPack is a verb of ITemplatesBuilder, which an engine implements and NetTiller.Core has none, so the core has no pair for it and no engine that implements the four verbs is referenced by this project (its TestTemplatesBuilder double does nothing for update and remove): the template scenarios of FeatureVerbContractScenarios.TemplateVerbs run on the TextExtract engine in TemplateVerbContractTests of NetTiller.Templates.TextExtract.Tests"),
			("remove-pack", "*", "RemovePack is a verb of ITemplatesBuilder, which an engine implements and NetTiller.Core has none, so the core has no pair for it and no engine that implements the four verbs is referenced by this project (its TestTemplatesBuilder double does nothing for update and remove): the template scenarios of FeatureVerbContractScenarios.TemplateVerbs run on the TextExtract engine in TemplateVerbContractTests of NetTiller.Templates.TextExtract.Tests"),
			("update-template", "*", "UpdateTemplate is a verb of ITemplatesBuilder, which an engine implements and NetTiller.Core has none, so the core has no pair for it and no engine that implements the four verbs is referenced by this project (its TestTemplatesBuilder double does nothing for update and remove): the template scenarios of FeatureVerbContractScenarios.TemplateVerbs run on the TextExtract engine in TemplateVerbContractTests of NetTiller.Templates.TextExtract.Tests"),
			("remove-template", "*", "RemoveTemplate is a verb of ITemplatesBuilder, which an engine implements and NetTiller.Core has none, so the core has no pair for it and no engine that implements the four verbs is referenced by this project (its TestTemplatesBuilder double does nothing for update and remove): the template scenarios of FeatureVerbContractScenarios.TemplateVerbs run on the TextExtract engine in TemplateVerbContractTests of NetTiller.Templates.TextExtract.Tests"),
		];

		// Assert
		Assert.Equal(expected, _omissions);
	}

	/// <summary>
	/// Verifies that every cell that runs as an expected red cell is in the list of omissions as such, so that a known gap is declared once and run once.
	/// </summary>
	[Fact]
	public void KnownRedCells_AreInTheListOfOmissions_AsExpectedRed()
	{
		// Assert
		Assert.All(_knownRed, static red => Assert.Contains(_omissions, omission => omission.Subject == red.Pair && omission.Scenario == red.Scenario && omission.Reason.StartsWith("expected red:", StringComparison.Ordinal)));
		Assert.Equal(_knownRed.Length, _omissions.Count(static omission => omission.Reason.StartsWith("expected red:", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies the number of cells, by a fixed count, so that a scenario that is added to a list of the contract is added to the table as well: twenty-seven pairs and fourteen scenarios, less the eight cells of the list of omissions.
	/// </summary>
	[Fact]
	public void Cells_CoverTheFourteenScenariosOfTheContract_ForEveryPair_ExceptTheOmittedCells()
	{
		// Assert
		Assert.Equal(14, RunScenarios().Count());
		Assert.Equal((28 * 14) - 8, Cells.Count);
		Assert.Equal(8, _omissions.Count(static omission => omission.Scenario != ALL_SCENARIOS));
	}

	private static IEnumerable<ContractScenario<IFeatureVerbContractHarness>> RunScenarios() =>
		FeatureVerbContractScenarios.All
			.Concat(FeatureVerbContractScenarios.ContainerSeams)
			.Concat(FeatureVerbContractScenarios.ScopeOpeners)
			.Concat(FeatureVerbContractScenarios.DomainItems);

	private sealed class PairHarness(string pair) : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } = [FeatureVerbPairs.Set(pair)];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}
	}
}
