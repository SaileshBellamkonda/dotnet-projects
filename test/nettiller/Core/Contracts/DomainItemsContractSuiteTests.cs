// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the scenario of the items that a credential domain adds and removes: the transcript sinks of the observability scope pass it, and the same verbs made to leak across builders fail it, with a message that
/// starts with the name of the scenario and names the item that was taken away or put in the wrong place. Every assertion of the scenario has a leaking verb that only it catches.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DomainItemsContractSuiteTests
{
	private const string SCENARIO = "Add_AndRemove_InOneDomain_LeaveTheDefaultAndTheOtherDomainsAlone";

	private const string DOMAIN_A = "domain-a";

	private const string DOMAIN_B = "domain-b";

	private const string FIRST = "transcript-sink.FirstTranscriptSink";

	private const string SECOND = "transcript-sink.SecondTranscriptSink";

	private enum Fault
	{
		None,
		RemoveDoesNothing,
		RemoveTakesAwayTheItemOfTheDefaultBuilder,
		RemoveTakesAwayTheItemOfAnotherDomain,
		AddPutsTheItemInAnotherDomainToo,
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the scenario is the only scenario of its list, that it has a clause that is a sentence, and that <see cref="FeatureVerbContractScenarios.Find"/> finds it.
	/// </summary>
	[Fact]
	public void DomainItems_AreTheOneScenario_FoundByName()
	{
		// Assert
		Assert.Equal([SCENARIO], FeatureVerbContractScenarios.DomainItems.Select(static scenario => scenario.Name));
		Assert.True(FeatureVerbContractScenarios.DomainItems[0].Clause.Length > 20);
		Assert.Same(FeatureVerbContractScenarios.DomainItems[0], FeatureVerbContractScenarios.Find(SCENARIO));
	}

	/// <summary>
	/// Verifies that the verbs of the transcript sinks, which keep every item in the domain of the builder that added it, pass the scenario.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task Scenario_OnVerbsThatKeepTheItemsInTheirDomain_Passes()
	{
		// Arrange
		Harness harness = new(Fault.None);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(SCENARIO).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a verb that leaks an item across builders fails the scenario with a message that names the item and the builders.
	/// </summary>
	/// <param name="faultName">The name of the fault.</param>
	/// <param name="message">A text that the message must contain.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(nameof(Fault.RemoveDoesNothing), "'" + FIRST + "', removed from the domain 'domain-a' on the seam 'transcript-sink', is still in force there.")]
	[InlineData(nameof(Fault.RemoveTakesAwayTheItemOfTheDefaultBuilder), "'" + FIRST + "', added by the default builder, is no longer in force after it was removed from the domain 'domain-a' on the seam 'transcript-sink': a removal in a domain must not take away the item of another builder.")]
	[InlineData(nameof(Fault.RemoveTakesAwayTheItemOfAnotherDomain), "'" + SECOND + "', added in the domain 'domain-b', is no longer in force there after a removal in the domain 'domain-a' on the seam 'transcript-sink': the domains must not take away each other's items.")]
	[InlineData(nameof(Fault.AddPutsTheItemInAnotherDomainToo), "'" + SECOND + "', added in the domain 'domain-b', is in force in the domain 'domain-a' on the seam 'transcript-sink': an item of one domain must stay in that domain.")]
	public async Task Scenario_OnAVerbThatLeaksAcrossBuilders_FailsWithTheNameOfTheScenario(string faultName, string message)
	{
		// Arrange
		Harness harness = new(Enum.Parse<Fault>(faultName));

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => FeatureVerbContractScenarios.Find(SCENARIO).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(SCENARIO + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(message, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a set that has no Remove verb, or whose items belong to the whole container, has the scenario reported as not applicable, never as passed.
	/// </summary>
	/// <param name="pair">The pair of verbs.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData("audit-sink")]
	[InlineData("credential-provider")]
	public async Task Scenario_OnASetOfAnotherShape_IsNotApplicable(string pair)
	{
		// Arrange
		Harness harness = new(Fault.None, FeatureVerbPairs.Set(pair));

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => FeatureVerbContractScenarios.Find(SCENARIO).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("an Add and a Remove verb on a seam whose items belong to a credential domain", skipped.Message, StringComparison.Ordinal);
	}

	private sealed class Harness(Fault fault, FeatureVerbSet? set = null) : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } = [set ?? Leaking(fault)];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}

		// The verbs of the transcript sinks, with the fault added to one of them: each fault is a call that the real verb does not make.
		private static FeatureVerbSet Leaking(Fault fault)
		{
			FeatureVerbSet real = FeatureVerbPairs.Set("transcript-sink");
			Action<INetTillerBuilder, string> add = real.Add!;
			Action<INetTillerBuilder, string> remove = real.Remove!;
			return real with
			{
				Add = fault == Fault.AddPutsTheItemInAnotherDomainToo
					? (builder, key) =>
					{
						add(builder, key);
						if (string.Equals(builder.Name, DOMAIN_B, StringComparison.Ordinal))
						{
							add(builder.Services.AddNetTiller(serviceKey: DOMAIN_A), key);
						}
					}
					: add,
				Remove = fault switch
				{
					Fault.RemoveDoesNothing => static (_, _) => { },
					Fault.RemoveTakesAwayTheItemOfTheDefaultBuilder => (builder, key) =>
					{
						remove(builder, key);
						remove(builder.Services.AddNetTiller(), key);
					},
					Fault.RemoveTakesAwayTheItemOfAnotherDomain => (builder, key) =>
					{
						remove(builder, key);
						remove(builder.Services.AddNetTiller(serviceKey: DOMAIN_B), SECOND);
					},
					_ => remove,
				},
			};
		}
	}
}
