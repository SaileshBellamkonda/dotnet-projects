// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Features;
using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.NetTiller.Core.Guards;

/// <summary>
/// Guards for the contract suite of the feature verbs: every scenario has its test in the xunit adapter and the other way round, as for the other suites of <c>NetTiller.TestKit</c>
/// (see <see cref="ContractSuiteGuardTests"/>, which also keeps the scenario files free of any test framework and of reflection). The scenarios of the container seams are not in the adapter: the composition of NetTiller.Core runs them by
/// name, and verbs written the wrong way fail them by name.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureVerbContractGuardTests
{
	private const string OTHER_OWNER = "Contoso.Other";

	/// <summary>
	/// Verifies that the adapter of the feature-verb contract has one test for each scenario, named like it, and no other test.
	/// </summary>
	[Fact]
	public void FeatureVerbAdapter_HasExactlyOneTestPerScenario()
	{
		// Arrange
		string[] scenarios = [.. FeatureVerbContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Act
		string[] tests =
		[
			.. typeof(FeatureVerbContractTests).GetMethods()
				.Where(static method => method.GetCustomAttributes(typeof(FactAttribute), inherit: false).Length > 0)
				.Select(static method => method.Name)
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.NotEmpty(scenarios);
		Assert.Equal(scenarios, tests);
	}

	/// <summary>
	/// Verifies that the scenario names are unique and that every scenario states the clause it checks in a sentence.
	/// </summary>
	[Fact]
	public void FeatureVerbScenarios_HaveUniqueNames_AndStateTheirClause()
	{
		// Arrange
		string[] names = [.. FeatureVerbContractScenarios.All.Select(static scenario => scenario.Name)];

		// Assert
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		Assert.All(FeatureVerbContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}

	/// <summary>
	/// Verifies that the scenarios of the container seams have names that differ from each other and from the scenarios of the xunit adapter, so that a name finds one scenario, and that each states its clause in a sentence.
	/// </summary>
	[Fact]
	public void ContainerSeamScenarios_HaveUniqueNames_AndStateTheirClause()
	{
		// Arrange
		string[] names = [.. FeatureVerbContractScenarios.All.Concat(FeatureVerbContractScenarios.ContainerSeams).Select(static scenario => scenario.Name)];

		// Assert
		Assert.NotEmpty(FeatureVerbContractScenarios.ContainerSeams);
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		Assert.All(FeatureVerbContractScenarios.ContainerSeams, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}

	/// <summary>
	/// Verifies that the composition of NetTiller.Core runs every scenario of the container seams as a test of the same name, so a scenario added to the list without a test fails here.
	/// </summary>
	[Fact]
	public void ContainerSeamScenarios_AreRunByTheCoreComposition_UnderTheirOwnNames()
	{
		// Arrange
		string[] scenarios = [.. FeatureVerbContractScenarios.ContainerSeams.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Act
		string[] tests =
		[
			.. typeof(CoreSeamVerbContractTests).GetMethods()
				.Where(static method => method.GetCustomAttributes(typeof(FactAttribute), inherit: false).Length > 0)
				.Select(static method => method.Name)
				.Intersect(scenarios, StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(scenarios, tests);
	}

	/// <summary>Gets the scenarios of the container seams.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> ContainerSeamScenarioNames => [.. FeatureVerbContractScenarios.ContainerSeams.Select(static scenario => scenario.Name)];

	/// <summary>
	/// Verifies that a harness which lists no verb set makes every scenario of the container seams not applicable, so a package that has none of the verbs is skipped and not passed.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(ContainerSeamScenarioNames))]
	public async Task ContainerSeamScenario_OnAHarnessWithoutVerbs_IsNotApplicable(string scenario)
	{
		// Arrange
		BrokenHarness harness = new([]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		_ = Assert.IsType<ContractNotApplicableException>(failure);
	}

	// The verbs written the wrong way, each with the scenario that must fail, the sets of the container seams it is written in (a fault is written in one set at a time, so a set is shown to be caught on its own) and a text
	// of the message. {first}, {second} and {owner} stand for the two keys and the owner of the set the fault is written in.
	private static readonly (string Scenario, Fault Fault, string[] Targets, string Message)[] _brokenVerbs =
	[
		(USE_FROM_THE_SAME_BUILDER, Fault.UseRecordsNoFindings, [FeatureSeams.ACTOR_PROVIDER], "Selecting '{second}' after '{first}' from the default builder recorded no information finding about '{second}' on the seam 'actor-provider'"),
		(USE_FROM_THE_SAME_BUILDER, Fault.UseRecordsAProblemForTheSameBuilder, [FeatureSeams.ACTOR_PROVIDER], "Selecting '{second}' after '{first}' from the default builder recorded a problem on the seam 'actor-provider'; replacing a selection of the same builder is not a clash."),
		(USE_FROM_THE_SAME_BUILDER, Fault.UseAppendsTheRegistration, [FeatureSeams.ACTOR_PROVIDER], "After '{second}' replaced '{first}' on the seam 'actor-provider', the service collection still holds what '{first}' owns"),
		(USE_FROM_THE_SAME_BUILDER, Fault.UseKeepsTheFirstRegistration, [FeatureSeams.ACTOR_PROVIDER], "After '{second}' replaced '{first}' on the seam 'actor-provider', the service collection still holds what '{first}' owns"),
		(USE_FROM_THE_SAME_BUILDER, Fault.UseFirstSelectionWins, [FeatureSeams.ACTOR_PROVIDER], "the items in force are [Selected {first}], but only '{second}' may be in force: the last selection wins."),
		(USE_FROM_THE_SAME_BUILDER, Fault.UseRecordsTheDomainScope, [FeatureSeams.ACTOR_PROVIDER], "the scope of the selection that the default builder made on the seam 'actor-provider': expected Container but was Domain."),
		(USE_FROM_ANOTHER_BUILDER, Fault.UseRecordsNoFindings, [FeatureSeams.ACTOR_PROVIDER], "no problem is recorded about '{second}': the seam belongs to the whole container"),
		(USE_FROM_ANOTHER_BUILDER, Fault.UseFirstSelectionWins, [FeatureSeams.ACTOR_PROVIDER], "no problem is recorded about '{second}': the seam belongs to the whole container"),
		(ADD_TWICE, Fault.AddKeepsASecondRegistrationOfTheSameType, [GATE_KIND, GUARD_KIND], "Add('{first}') a second time changed the service registrations on the seam 'governance'"),
		(ADD_OTHER_OVERLOAD, Fault.AddOverloadRegistersTheItemAgain, [GATE_KIND, GUARD_KIND], "Adding '{first}' through the other overload after Add('{first}') added it changed the service registrations on the seam 'governance'"),
		(ADD_OTHER_OVERLOAD, Fault.AddOverloadRegistersTheItemTwice, [GATE_KIND, GUARD_KIND], "After the first route added '{first}', 2 registrations of the service collection belong to it on the seam 'governance', but a route registers an item once."),
		(ADD_ORDER, Fault.AddMovesTheEarlierItemToTheEnd, [GATE_KIND, GUARD_KIND], "but they must be in force in the order they were added: '{first}' and then '{second}'."),
		(ADD_ORDER, Fault.AddInsertsTheRegistrationAtTheFront, [GATE_KIND, GUARD_KIND], "everything '{first}' owns must come before everything '{second}' owns"),
		(ADD_ORDER, Fault.AddOrdersTheRegistrationsByKey, [GATE_KIND, GUARD_KIND], "everything '{second}' owns must come before everything '{first}' owns"),
		(REMOVE_IN_FORCE, Fault.RemoveKeepsTheRegistrations, [GATE_KIND, GUARD_KIND], "the service collection still holds what '{first}' owns on the seam 'governance': a removal drops the registrations of the item."),
		(REMOVE_IN_FORCE, Fault.RemoveTakesOutTheOtherItem, [GATE_KIND, GUARD_KIND], "Remove('{first}') of an item that was in force left [Added {first}] in force on the seam 'governance'."),
		(OWNER_SCENARIO, Fault.UseRecordsUnderAnotherOwner, [FeatureSeams.ACTOR_PROVIDER], "The record (Selected) about '{first}' on the seam 'actor-provider' carries the owner 'Contoso.Other', but the set names '{owner}'"),
		(OWNER_SCENARIO, Fault.UseRecordsTheProblemUnderAnotherOwner, [FeatureSeams.ACTOR_PROVIDER], "The Problem finding about '{first}' on the seam 'actor-provider' carries the owner 'Contoso.Other', but the set names '{owner}'"),
		(OWNER_SCENARIO, Fault.AddRecordsUnderAnotherOwner, [GATE_KIND, GUARD_KIND], "The record (Added) about '{first}' on the seam 'governance' carries the owner 'Contoso.Other', but the set names '{owner}'"),
		(OWNER_SCENARIO, Fault.RemoveRecordsUnderAnotherOwner, [GATE_KIND, GUARD_KIND], "The record (Removed) about '{first}' on the seam 'governance' carries the owner 'Contoso.Other', but the set names '{owner}'"),
	];

	/// <summary>Gets the verbs written the wrong way, each with the scenario that must fail, the set it is written in and what its message must say.</summary>
	/// <value>One row for each fault and each set it is written in: the scenario, the fault, the set (the seam of the actor provider, or the kind of the write gate or the connection guard) and a text of the message.</value>
	public static TheoryData<string, string, string, string> BrokenVerbs
	{
		get
		{
			TheoryData<string, string, string, string> rows = [];
			foreach ((string scenario, Fault fault, string[] targets, string message) in _brokenVerbs)
			{
				foreach (string target in targets)
				{
					FeatureVerbSet set = CoreSeamVerbContractTests.ContainerSeamSets.First(candidate => IsTarget(candidate, target));
					rows.Add(scenario, fault.ToString(), target, message.Replace("{first}", set.Keys[0], StringComparison.Ordinal).Replace("{second}", set.Keys[1], StringComparison.Ordinal).Replace("{owner}", set.Owner, StringComparison.Ordinal));
				}
			}

			return rows;
		}
	}

	/// <summary>
	/// Verifies that a verb of the actor provider, the write gate or the connection guard written the wrong way fails the scenario of the clause it breaks, that the message starts with the name of the scenario, and that each
	/// of the sets is caught when it alone is broken: a selection that appends, keeps the first registration, lets the first selection win, records the scope of a credential domain or another owner, an add that registers
	/// twice, moves the earlier item or puts its registration out of order, a removal that keeps the registrations or takes out the other item, and a record under another owner.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="fault">The name of the fault.</param>
	/// <param name="target">The set the fault is written in.</param>
	/// <param name="message">A text the message must contain.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(BrokenVerbs))]
	public async Task Scenario_OnAVerbOfTheContainerSeamsThatBreaksTheClause_FailsWithTheNameOfTheScenario(string scenario, string fault, string target, string message)
	{
		// Arrange
		Fault broken = Enum.Parse<Fault>(fault);
		BrokenHarness harness = new([.. CoreSeamVerbContractTests.ContainerSeamSets.Select(set => IsTarget(set, target) ? Break(set, broken) : set)]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		ContractViolationException violation = Assert.IsType<ContractViolationException>(failure);
		Assert.StartsWith($"{scenario}: ", violation.Message, StringComparison.Ordinal);
		Assert.Contains(message, violation.Message, StringComparison.Ordinal);
	}

	private const string USE_FROM_THE_SAME_BUILDER = "Use_OnAnExclusiveSeamOfTheContainer_FromTheSameBuilder_ReplacesAndRecordsInformation";

	private const string USE_FROM_ANOTHER_BUILDER = "Use_OnAnExclusiveSeamOfTheContainer_FromAnotherBuilder_RecordsAProblem";

	private const string ADD_TWICE = "Add_TheSameItemTwice_ChangesNothingTheSecondTime";

	private const string ADD_OTHER_OVERLOAD = "Add_TheSameItemThroughItsOtherOverload_ChangesNothing";

	private const string ADD_ORDER = "Add_TwoItems_AreInForceInTheOrderTheyWereAdded";

	private const string REMOVE_IN_FORCE = "Remove_OfAnItemInForce_DropsItsRegistrationsAndKeepsTheOthers";

	private const string OWNER_SCENARIO = "Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding";

	private const string GATE_KIND = CoreSeamVerbContractTests.GATE_KIND;

	private const string GUARD_KIND = CoreSeamVerbContractTests.GUARD_KIND;

	private enum Fault
	{
		UseRecordsNoFindings,
		UseRecordsAProblemForTheSameBuilder,
		UseAppendsTheRegistration,
		UseKeepsTheFirstRegistration,
		UseFirstSelectionWins,
		UseRecordsTheDomainScope,
		UseRecordsUnderAnotherOwner,
		UseRecordsTheProblemUnderAnotherOwner,
		AddKeepsASecondRegistrationOfTheSameType,
		AddOverloadRegistersTheItemAgain,
		AddOverloadRegistersTheItemTwice,
		AddMovesTheEarlierItemToTheEnd,
		AddInsertsTheRegistrationAtTheFront,
		AddOrdersTheRegistrationsByKey,
		AddRecordsUnderAnotherOwner,
		RemoveKeepsTheRegistrations,
		RemoveTakesOutTheOtherItem,
		RemoveRecordsUnderAnotherOwner,
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// The sets of the actor provider are found by their seam, the ones of the write gate and the connection guard by the kind that starts each of their keys.
	private static bool IsTarget(FeatureVerbSet set, string target) =>
		string.Equals(set.Seam, target, StringComparison.Ordinal) || set.Keys[0].StartsWith(target + ".", StringComparison.Ordinal);

	private static string OtherKey(FeatureVerbSet set, string key) => set.Keys.First(candidate => !string.Equals(candidate, key, StringComparison.Ordinal));

	// A verb written the wrong way in one place: the set keeps the verbs of NetTiller.Core except the one the fault replaces, so a scenario that passes on those verbs and fails on this one is shown to check its clause.
	private static FeatureVerbSet Break(FeatureVerbSet set, Fault fault) => fault switch
	{
		Fault.UseRecordsNoFindings when set.Use is not null => set with { Use = (builder, key) => builder.RecordFeature(set.Seam, key, FeatureAction.Selected, set.Scope, set.Owner!) },
		Fault.UseRecordsAProblemForTheSameBuilder when set.Use is not null => set with
		{
			Use = (builder, key) =>
			{
				_ = builder.RecordFeature(set.Seam, key, FeatureAction.Selected, set.Scope, set.Owner!);
				_ = builder.RecordFinding(set.Seam, key, FeatureSeverity.Problem, "The selection replaced another one.", set.Owner!);
			},
		},
		Fault.UseAppendsTheRegistration when set.Use is not null => set with
		{
			Use = (builder, key) =>
			{
				AddAll(builder.Services, RegistrationsOf(set.Use, key));
				FeatureOperations.Select(builder, set.Owner!, set.Seam, key, set.Scope);
			},
		},
		Fault.UseKeepsTheFirstRegistration when set.Use is not null => set with
		{
			Use = (builder, key) =>
			{
				if (!HoldsAnActorProvider(builder.Services))
				{
					AddAll(builder.Services, RegistrationsOf(set.Use, key));
				}

				FeatureOperations.Select(builder, set.Owner!, set.Seam, key, set.Scope);
			},
		},
		Fault.UseFirstSelectionWins when set.Use is not null => set with
		{
			Use = (builder, key) =>
			{
				if (!HoldsAnActorProvider(builder.Services))
				{
					SelectAs(set, builder, key, set.Scope, set.Owner!);
				}
			},
		},
		Fault.UseRecordsTheDomainScope when set.Use is not null => set with { Use = (builder, key) => SelectAs(set, builder, key, FeatureScope.Domain, set.Owner!) },
		Fault.UseRecordsUnderAnotherOwner when set.Use is not null => set with { Use = (builder, key) => SelectAs(set, builder, key, set.Scope, OTHER_OWNER) },
		Fault.UseRecordsTheProblemUnderAnotherOwner when set.Use is not null => set with
		{
			Use = (builder, key) =>
			{
				int problems = ProblemsAbout(builder.Services, key);
				set.Use(builder, key);
				if (ProblemsAbout(builder.Services, key) > problems)
				{
					_ = builder.RecordFinding(set.Seam, key, FeatureSeverity.Problem, "The selection replaced another one.", OTHER_OWNER);
				}
			},
		},
		Fault.AddKeepsASecondRegistrationOfTheSameType when set.Add is not null && set.Remove is not null => set with { Add = RegistersAgain(set.Add) },
		Fault.AddOverloadRegistersTheItemAgain when set.AddOverload is not null => set with { AddOverload = RegistersAgain(set.AddOverload) },
		Fault.AddOverloadRegistersTheItemTwice when set.AddOverload is not null => set with
		{
			AddOverload = (builder, key) =>
			{
				int known = builder.Services.Count;
				set.AddOverload(builder, key);
				AddAll(builder.Services, [.. builder.Services.Skip(known)]);
			},
		},
		Fault.AddMovesTheEarlierItemToTheEnd when set.Add is not null && set.Remove is not null => set with
		{
			Add = (builder, key) =>
			{
				set.Add(builder, key);
				if (FeatureOperations.Remove(builder, set.Owner!, set.Seam, OtherKey(set, key), set.Scope))
				{
					_ = FeatureOperations.Add(builder, set.Owner!, set.Seam, OtherKey(set, key), set.Scope);
				}
			},
		},
		Fault.AddInsertsTheRegistrationAtTheFront when set.Add is not null && set.Owns is not null => set with
		{
			Add = (builder, key) =>
			{
				int known = builder.Services.Count;
				set.Add(builder, key);
				MoveTo(builder.Services, known, 0);
			},
		},
		Fault.AddOrdersTheRegistrationsByKey when set.Add is not null && set.Owns is not null => set with
		{
			Add = (builder, key) =>
			{
				int known = builder.Services.Count;
				set.Add(builder, key);
				int other = builder.Services.Take(known).ToList().FindIndex(descriptor => set.Owns(new ServiceCollection { descriptor }, OtherKey(set, key), null));
				if (string.Equals(key, set.Keys[0], StringComparison.Ordinal) && other >= 0)
				{
					MoveTo(builder.Services, known, other);
				}
			},
		},
		Fault.AddRecordsUnderAnotherOwner when set.Add is not null => set with { Add = (builder, key) => FeatureOperations.Add(builder, OTHER_OWNER, set.Seam, key, set.Scope) },
		Fault.RemoveKeepsTheRegistrations when set.Remove is not null => set with { Remove = (builder, key) => FeatureOperations.Remove(builder, set.Owner!, set.Seam, key, set.Scope) },
		Fault.RemoveTakesOutTheOtherItem when set.Remove is not null => set with { Remove = (builder, key) => FeatureOperations.Remove(builder, set.Owner!, set.Seam, OtherKey(set, key), set.Scope) },
		Fault.RemoveRecordsUnderAnotherOwner when set.Remove is not null => set with { Remove = (builder, key) => FeatureOperations.Remove(builder, OTHER_OWNER, set.Seam, key, set.Scope) },
		_ => set,
	};

	// What a verb registers on a collection of its own: the registrations a broken verb makes again, or makes in the place of the real ones.
	private static List<ServiceDescriptor> RegistrationsOf(Action<INetTillerBuilder, string>? verb, string key)
	{
		ServiceCollection own = new();
		INetTillerBuilder builder = own.AddNetTiller(serviceKey: null);
		int known = own.Count;
		verb!(builder, key);
		return [.. own.Skip(known)];
	}

	// A verb that makes its registrations on every call, so that a call for an item that is in force adds them a second time.
	private static Action<INetTillerBuilder, string> RegistersAgain(Action<INetTillerBuilder, string> verb) =>
		(builder, key) =>
		{
			verb(builder, key);
			AddAll(builder.Services, RegistrationsOf(verb, key));
		};

	// The selection of an exclusive seam as the real verb makes it, the earlier registration replaced, with the scope and the owner that the broken verb records.
	private static void SelectAs(FeatureVerbSet set, INetTillerBuilder builder, string key, FeatureScope scope, string owner)
	{
		_ = builder.Services.RemoveAll<IActorProvider>();
		AddAll(builder.Services, RegistrationsOf(set.Use, key));
		FeatureOperations.Select(builder, owner, set.Seam, key, scope);
	}

	private static bool HoldsAnActorProvider(IServiceCollection services) => services.Any(static descriptor => descriptor.ServiceType == typeof(IActorProvider));

	private static void AddAll(IServiceCollection services, List<ServiceDescriptor> descriptors)
	{
		foreach (ServiceDescriptor descriptor in descriptors)
		{
			services.Add(descriptor);
		}
	}

	// Takes the registrations from a position to the end of the collection and puts them in front of another position.
	private static void MoveTo(IServiceCollection services, int from, int to)
	{
		List<ServiceDescriptor> moved = [.. services.Skip(from)];
		for (int at = services.Count - 1; at >= from; at--)
		{
			services.RemoveAt(at);
		}

		for (int at = 0; at < moved.Count; at++)
		{
			services.Insert(to + at, moved[at]);
		}
	}

	private static int ProblemsAbout(IServiceCollection services, string key)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>().Findings.Count(finding => string.Equals(finding.Key, key, StringComparison.OrdinalIgnoreCase) && finding.Severity == FeatureSeverity.Problem);
	}

	private sealed class BrokenHarness(IReadOnlyList<FeatureVerbSet> sets) : IFeatureVerbContractHarness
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
