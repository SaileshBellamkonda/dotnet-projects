// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;
using GoldBull.NetTiller.Templates.TextExtract.Providers;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Runs the scenarios of <see cref="FeatureVerbContractScenarios.TemplateVerbs"/> on the verbs of the TextExtract engine, as one call of <c>UseTextExtractTemplates</c> for each operation, and shows that each assertion of the scenarios is
/// caught: the same verbs written the wrong way, one fault at a time, fail the scenario of the clause they break with a message that starts with its name.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateVerbContractTests
{
	private const string OWNER = "Contoso.Templates";
	private const string SEAM = "template-engine";
	private const string PACK_ONE = "pack-one";
	private const string PACK_TWO = "pack-two";
	private const string TEMPLATE_ONE = "acme_os.show_one";
	private const string TEMPLATE_TWO = "acme_os.show_two";

	private const string ADD_PACK = "AddPack_TheSamePackTwice_ChangesNothingTheSecondTime";
	private const string REMOVE_PACK = "RemovePack_OfAnAbsentPack_RecordsInformationNotAProblem";
	private const string UPDATE_TEMPLATE = "UpdateTemplate_OfAnAbsentTemplate_RecordsAProblem";
	private const string REMOVE_TEMPLATE = "RemoveTemplate_OfAnAbsentTemplate_RecordsInformationNotAProblem";

	private static readonly string[] _scenarios = [ADD_PACK, REMOVE_PACK, UPDATE_TEMPLATE, REMOVE_TEMPLATE];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private enum Fault
	{
		AddRecordsAProblem,
		AddDoesNothing,
		AddRecordsAProblemTheSecondTime,
		AddWritesAFindingEachCall,
		AddRegistersAgain,
		AddAddsARecordEachCall,
		AddLosesThePackTheSecondTime,
		RemovePackRecordsAProblem,
		RemovePackRecordsNothing,
		RemovePackPutsAnItemInForce,
		RemovePackLeavesAPackHeld,
		UpdateRecordsNothing,
		UpdateRecordsOnlyInformation,
		UpdatePutsAnItemInForce,
		RemoveTemplateRecordsAProblem,
		RemoveTemplateRecordsNothing,
		RemoveTemplatePutsAnItemInForce,
	}

	/// <summary>Gets the names of the scenarios of the list, written out.</summary>
	/// <value>One row for each scenario.</value>
	public static TheoryData<string> ScenarioNames => [.. _scenarios];

	/// <summary>Gets the faults, each with the scenario that must fail, and a text of its message.</summary>
	/// <value>One row for each fault: the scenario, the fault and a text that the message contains.</value>
	public static TheoryData<string, string, string> Faults => new()
	{
		{ ADD_PACK, nameof(Fault.AddRecordsAProblem), "Add('pack-one') recorded a problem about the pack on the seam 'template-engine'; adding a pack is not a clash." },
		{ ADD_PACK, nameof(Fault.AddDoesNothing), "After Add('pack-one') the service collection holds nothing that the pack 'pack-one' owns on the seam 'template-engine': the verb did not add the pack." },
		{ ADD_PACK, nameof(Fault.AddRecordsAProblemTheSecondTime), "Add('pack-one') a second time recorded a problem about the pack on the seam 'template-engine'; adding the same pack again is not a clash." },
		{ ADD_PACK, nameof(Fault.AddWritesAFindingEachCall), "Add('pack-one') a second time wrote 1 finding(s) about the pack on the seam 'template-engine'. Adding the same pack again must change nothing." },
		{ ADD_PACK, nameof(Fault.AddRegistersAgain), "Add('pack-one') a second time changed the service registrations on the seam 'template-engine'" },
		{ ADD_PACK, nameof(Fault.AddAddsARecordEachCall), "Add('pack-one') a second time added 1 record(s) about the pack to the history of the seam 'template-engine'. Adding the same pack again must change nothing." },
		{ ADD_PACK, nameof(Fault.AddLosesThePackTheSecondTime), "After Add('pack-one') a second time the service collection holds nothing that the pack 'pack-one' owns on the seam 'template-engine'." },
		{ REMOVE_PACK, nameof(Fault.RemovePackRecordsAProblem), "Remove('pack-one') of a pack that was never added recorded a problem on the seam 'template-engine'; removing an absent pack is information" },
		{ REMOVE_PACK, nameof(Fault.RemovePackRecordsNothing), "Remove('pack-one') of a pack that was never added recorded no information finding about it on the seam 'template-engine'" },
		{ REMOVE_PACK, nameof(Fault.RemovePackPutsAnItemInForce), "Remove('pack-one') of a pack that was never added left [Selected pack-one] in force on the seam 'template-engine'." },
		{ REMOVE_PACK, nameof(Fault.RemovePackLeavesAPackHeld), "After Remove('pack-one') of a pack that was never added the service collection holds what the pack 'pack-one' owns on the seam 'template-engine'." },
		{ UPDATE_TEMPLATE, nameof(Fault.UpdateRecordsNothing), "Update('acme_os.show_one') of a template that no pack holds recorded no problem about it on the seam 'template-engine'" },
		{ UPDATE_TEMPLATE, nameof(Fault.UpdateRecordsOnlyInformation), "Update('acme_os.show_one') of a template that no pack holds recorded no problem about it on the seam 'template-engine'" },
		{ UPDATE_TEMPLATE, nameof(Fault.UpdatePutsAnItemInForce), "Update('acme_os.show_one') of a template that no pack holds put [Selected acme_os.show_one] in force on the seam 'template-engine'" },
		{ REMOVE_TEMPLATE, nameof(Fault.RemoveTemplateRecordsAProblem), "Remove('acme_os.show_one') of a template that no pack holds recorded a problem on the seam 'template-engine'; removing an absent template is information" },
		{ REMOVE_TEMPLATE, nameof(Fault.RemoveTemplateRecordsNothing), "Remove('acme_os.show_one') of a template that no pack holds recorded no information finding about it on the seam 'template-engine'" },
		{ REMOVE_TEMPLATE, nameof(Fault.RemoveTemplatePutsAnItemInForce), "Remove('acme_os.show_one') of a template that no pack holds left [Selected acme_os.show_one] in force on the seam 'template-engine'." },
	};

	private static string PlatformOf(string packId) => packId == PACK_ONE ? "acme_one" : "acme_two";

	private static TemplatePack PackOf(string packId) =>
		Pack(packId, Source(Catalog((PlatformOf(packId), "show it", "show_it")), new Dictionary<string, string> { ["show_it"] = Identified("it") }), PlatformOf(packId));

	// Whether the engine serves the platform of a pack: the registration that the verb made lists it.
	private static bool Holds(IServiceCollection services, string packId) =>
		services.Select(static descriptor => descriptor.ImplementationInstance as TemplateEngineRegistration).OfType<TemplateEngineRegistration>().Any(registration => registration.Platforms.Contains(PlatformOf(packId), StringComparer.Ordinal));

	private static (string Platform, string Name) Split(string key) => (key[..key.IndexOf('.', StringComparison.Ordinal)], key[(key.IndexOf('.', StringComparison.Ordinal) + 1)..]);

	private static FeatureVerbSet PackSet() => new()
	{
		Seam = SEAM,
		Scope = FeatureScope.Container,
		Keys = [PACK_ONE, PACK_TWO],
		Add = static (builder, key) => _ = builder.UseTextExtractTemplates(templates => templates.AddPack(OWNER, PackOf(key))),
		Remove = static (builder, key) => _ = builder.UseTextExtractTemplates(templates => templates.RemovePack(OWNER, key)),
		Owns = static (services, key, _) => Holds(services, key),
	};

	private static FeatureVerbSet TemplateSet() => new()
	{
		Seam = SEAM,
		Scope = FeatureScope.Container,
		Keys = [TEMPLATE_ONE, TEMPLATE_TWO],
		Update = static (builder, key) => _ = builder.UseTextExtractTemplates(templates => templates.UpdateTemplate(OWNER, Split(key).Platform, Split(key).Name, Identified("it"))),
		Remove = static (builder, key) => _ = builder.UseTextExtractTemplates(templates => templates.RemoveTemplate(OWNER, Split(key).Platform, Split(key).Name)),
	};

	// The verbs written the wrong way in one place: the set keeps the verbs of the engine except the one that the fault replaces.
	private static FeatureVerbSet Broken(Fault fault)
	{
		FeatureVerbSet pack = PackSet();
		FeatureVerbSet template = TemplateSet();
		int calls = 0;
		return fault switch
		{
			Fault.AddRecordsAProblem => pack with { Add = (builder, key) => { pack.Add!(builder, key); _ = builder.RecordFinding(SEAM, key, FeatureSeverity.Problem, "The pack was added.", OWNER); } },
			Fault.AddDoesNothing => pack with { Add = static (_, _) => { } },
			Fault.AddRecordsAProblemTheSecondTime => pack with
			{
				Add = (builder, key) =>
				{
					pack.Add!(builder, key);
					if (++calls > 1)
					{
						_ = builder.RecordFinding(SEAM, key, FeatureSeverity.Problem, "The pack was added again.", OWNER);
					}
				},
			},
			Fault.AddWritesAFindingEachCall => pack with
			{
				Add = (builder, key) =>
				{
					pack.Add!(builder, key);
					if (++calls > 1)
					{
						_ = builder.RecordFinding(SEAM, key, FeatureSeverity.Information, "The pack was added again.", OWNER);
					}
				},
			},
			Fault.AddRegistersAgain => pack with { Add = (builder, key) => { pack.Add!(builder, key); builder.Services.AddSingleton(new object()); } },
			Fault.AddAddsARecordEachCall => pack with
			{
				Add = (builder, key) =>
				{
					pack.Add!(builder, key);
					if (++calls > 1)
					{
						_ = builder.RecordFeature(SEAM, key, FeatureAction.Added, FeatureScope.Container, OWNER);
					}
				},
			},
			Fault.AddLosesThePackTheSecondTime => pack with
			{
				Add = (builder, key) =>
				{
					pack.Add!(builder, key);
					if (++calls > 1)
					{
						// The registration is replaced by one that serves nothing, so the number of registrations stays what it was.
						for (int index = 0; index < builder.Services.Count; index++)
						{
							if (builder.Services[index].ImplementationInstance is TemplateEngineRegistration)
							{
								builder.Services[index] = ServiceDescriptor.Singleton(new TemplateEngineRegistration("textextract", [], OWNER, static _ => throw new InvalidOperationException("The parser is not created in these tests.")));
							}
						}
					}
				},
			},
			Fault.RemovePackRecordsAProblem => pack with { Remove = (builder, key) => _ = builder.RecordFinding(SEAM, key, FeatureSeverity.Problem, "There was no pack.", OWNER) },
			Fault.RemovePackRecordsNothing => pack with { Remove = static (_, _) => { } },
			Fault.RemovePackPutsAnItemInForce => pack with { Remove = (builder, key) => { pack.Remove!(builder, key); FeatureOperations.Select(builder, OWNER, SEAM, key, FeatureScope.Container); } },
			Fault.RemovePackLeavesAPackHeld => pack with
			{
				Remove = (builder, key) =>
				{
					pack.Remove!(builder, key);
					builder.Services.AddSingleton(new TemplateEngineRegistration("textextract", [PlatformOf(key)], OWNER, static _ => throw new InvalidOperationException("The parser is not created in these tests.")));
				},
			},
			Fault.UpdateRecordsNothing => template with { Update = static (_, _) => { } },
			Fault.UpdateRecordsOnlyInformation => template with { Update = (builder, key) => _ = builder.RecordFinding(SEAM, key, FeatureSeverity.Information, "There was no template.", OWNER) },
			Fault.UpdatePutsAnItemInForce => template with { Update = (builder, key) => { template.Update!(builder, key); FeatureOperations.Select(builder, OWNER, SEAM, key, FeatureScope.Container); } },
			Fault.RemoveTemplateRecordsAProblem => template with { Remove = (builder, key) => _ = builder.RecordFinding(SEAM, key, FeatureSeverity.Problem, "There was no template.", OWNER) },
			Fault.RemoveTemplateRecordsNothing => template with { Remove = static (_, _) => { } },
			Fault.RemoveTemplatePutsAnItemInForce => template with { Remove = (builder, key) => { template.Remove!(builder, key); FeatureOperations.Select(builder, OWNER, SEAM, key, FeatureScope.Container); } },
			_ => throw new ArgumentOutOfRangeException(nameof(fault), fault, "The fault is not written."),
		};
	}

	/// <summary>
	/// Verifies the list by a fixed literal: the four scenarios in the order of the operations, each with a clause that is a sentence, each found by name through <see cref="FeatureVerbContractScenarios.Find"/>, and no name that
	/// another list of the contract has.
	/// </summary>
	[Fact]
	public void TemplateVerbs_AreTheFourScenarios_FoundByName_AndNoOtherListHasTheirNames()
	{
		// Arrange
		IEnumerable<string> others = FeatureVerbContractScenarios.All.Concat(FeatureVerbContractScenarios.ContainerSeams).Concat(FeatureVerbContractScenarios.PackageSeams).Concat(FeatureVerbContractScenarios.ScopeOpeners).Concat(FeatureVerbContractScenarios.DomainItems).Select(static scenario => scenario.Name);

		// Assert
		Assert.Equal(
			[
				"AddPack_TheSamePackTwice_ChangesNothingTheSecondTime",
				"RemovePack_OfAnAbsentPack_RecordsInformationNotAProblem",
				"UpdateTemplate_OfAnAbsentTemplate_RecordsAProblem",
				"RemoveTemplate_OfAnAbsentTemplate_RecordsInformationNotAProblem",
			],
			FeatureVerbContractScenarios.TemplateVerbs.Select(static scenario => scenario.Name));
		Assert.All(FeatureVerbContractScenarios.TemplateVerbs, static scenario =>
		{
			Assert.True(scenario.Clause.Length > 20);
			Assert.Same(scenario, FeatureVerbContractScenarios.Find(scenario.Name));
		});
		Assert.Empty(others.Intersect(_scenarios, StringComparer.Ordinal));
	}

	/// <summary>Verifies that the verbs of the engine pass every scenario of the list, on a set of packs and a set of templates together.</summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(ScenarioNames))]
	public async Task Scenario_OnTheVerbsOfTheEngine_Passes(string scenario)
	{
		// Arrange
		EngineHarness harness = new(PackSet(), TemplateSet());

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>Verifies that a verb written the wrong way fails the scenario of the clause it breaks, with a message that starts with the name of the scenario and says what was wrong.</summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="fault">The name of the fault.</param>
	/// <param name="message">A text that the message contains.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Faults))]
	public async Task Scenario_OnAVerbThatBreaksTheClause_FailsWithTheNameOfTheScenario(string scenario, string fault, string message)
	{
		// Arrange
		Fault broken = Enum.Parse<Fault>(fault);
		EngineHarness harness = new(Broken(broken));

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(message, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a harness with no set, with a set of another seam, or with the sets of the other kind only, makes each scenario not applicable and never passed: a set of packs fits the two scenarios about packs, a set of templates the two about templates.</summary>
	/// <param name="shape">The sets of the harness: none, a seam that is not the one of the template engine, packs only or templates only.</param>
	/// <param name="scenario">The name of the scenario.</param>
	/// <param name="applicable">Whether the scenario fits the sets.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData("none", ADD_PACK, false)]
	[InlineData("none", REMOVE_PACK, false)]
	[InlineData("none", UPDATE_TEMPLATE, false)]
	[InlineData("none", REMOVE_TEMPLATE, false)]
	[InlineData("another-seam", ADD_PACK, false)]
	[InlineData("another-seam", REMOVE_PACK, false)]
	[InlineData("another-seam", UPDATE_TEMPLATE, false)]
	[InlineData("another-seam", REMOVE_TEMPLATE, false)]
	[InlineData("packs", ADD_PACK, true)]
	[InlineData("packs", REMOVE_PACK, true)]
	[InlineData("packs", UPDATE_TEMPLATE, false)]
	[InlineData("packs", REMOVE_TEMPLATE, false)]
	[InlineData("templates", ADD_PACK, false)]
	[InlineData("templates", REMOVE_PACK, false)]
	[InlineData("templates", UPDATE_TEMPLATE, true)]
	[InlineData("templates", REMOVE_TEMPLATE, true)]
	public async Task Scenario_OnSetsThatDoNotFitIt_IsNotApplicable(string shape, string scenario, bool applicable)
	{
		// Arrange
		FeatureVerbSet[] sets = shape switch
		{
			"none" => [],
			"another-seam" => [PackSet() with { Seam = FeatureSeams.GOVERNANCE }, TemplateSet() with { Seam = FeatureSeams.GOVERNANCE }],
			"packs" => [PackSet()],
			_ => [TemplateSet()],
		};
		EngineHarness harness = new(sets);

		// Act
		Exception? outcome = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		if (applicable)
		{
			Assert.Null(outcome);
		}
		else
		{
			_ = Assert.IsType<ContractNotApplicableException>(outcome);
		}
	}

	private sealed class EngineHarness(params IReadOnlyList<FeatureVerbSet> sets) : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } = sets;

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTillerWithDefaultDrivers(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}
	}
}
