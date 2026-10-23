// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the scenario of the verbs that open a scope builder, <see cref="FeatureVerbContractScenarios.ScopeOpeners"/>: an opener that changes nothing passes, and an opener that adds an item, registers a service without
/// recording it or records a finding fails the scenario with a message that starts with its name and says what changed. The scenario also needs one verb of the set to have recorded an item before the opener runs, and is not
/// applicable to a harness that lists no opener.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScopeOpenerContractSuiteTests
{
	private const string SCENARIO = "Configure_WithAnEmptyCallback_LeavesTheFeatureLogUnchanged";

	private enum Fault
	{
		None,
		OpenerAddsAnItem,
		OpenerRegistersWithoutRecording,
		OpenerRecordsAFinding,
		OpenerAddsAndRemovesAnItem,
		VerbBeforeTheOpenerRecordsNothing,
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the scenario of the openers is the only scenario of its list, that it has a clause that is a sentence, and that <see cref="FeatureVerbContractScenarios.Find"/> finds it.
	/// </summary>
	[Fact]
	public void ScopeOpeners_AreTheOneScenario_FoundByName()
	{
		// Assert
		Assert.Equal([SCENARIO], FeatureVerbContractScenarios.ScopeOpeners.Select(static scenario => scenario.Name));
		Assert.True(FeatureVerbContractScenarios.ScopeOpeners[0].Clause.Length > 20);
		Assert.Same(FeatureVerbContractScenarios.ScopeOpeners[0], FeatureVerbContractScenarios.Find(SCENARIO));
	}

	/// <summary>
	/// Verifies that an opener that changes nothing passes, with a verb of the set that selects an item and with one that adds an item.
	/// </summary>
	/// <param name="useVerb">Whether the set offers a verb that selects an item instead of one that adds an item.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Scenario_OnAnOpenerThatChangesNothing_Passes(bool useVerb)
	{
		// Arrange
		Harness harness = new(Fault.None, useVerb);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(SCENARIO).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that an opener that changes what the log holds, or the service collection, fails the scenario with a message that starts with the name of the scenario and says what changed.
	/// </summary>
	/// <param name="faultName">The name of the fault.</param>
	/// <param name="message">A text that the message must contain.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(nameof(Fault.OpenerAddsAnItem), "changed the items in force: there were")]
	[InlineData(nameof(Fault.OpenerRegistersWithoutRecording), "changed the service registrations: there were")]
	[InlineData(nameof(Fault.OpenerRecordsAFinding), "changed the findings of the feature log: there were 0 and there are 1.")]
	[InlineData(nameof(Fault.OpenerAddsAndRemovesAnItem), "changed the history of the feature log: it held")]
	[InlineData(nameof(Fault.VerbBeforeTheOpenerRecordsNothing), "The verb that ran before the opener recorded nothing about 'audit-sink.FirstSink' on the seam 'governance'")]
	public async Task Scenario_OnABrokenOpener_FailsWithTheNameOfTheScenario(string faultName, string message)
	{
		// Arrange
		Harness harness = new(Enum.Parse<Fault>(faultName), useVerb: false);

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => FeatureVerbContractScenarios.Find(SCENARIO).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(SCENARIO + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(message, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a harness whose sets list no opener has the scenario reported as not applicable, never as passed.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task Scenario_OnAHarnessWithoutAnOpener_IsNotApplicable()
	{
		// Arrange
		Harness harness = new(Fault.None, useVerb: false) { WithoutOpener = true };

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => FeatureVerbContractScenarios.Find(SCENARIO).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("lists the call that opens its scope builder", skipped.Message, StringComparison.Ordinal);
	}

	private sealed class Harness(Fault fault, bool useVerb) : IFeatureVerbContractHarness
	{
		public bool WithoutOpener { get; init; }

		public IReadOnlyList<FeatureVerbSet> VerbSets => [Set()];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}

		private static void Select(INetTillerBuilder builder, string key) => _ = builder.ConfigureGovernance(governance => _ = key.EndsWith(nameof(FirstSink), StringComparison.Ordinal) ? governance.AddAuditSink<FirstSink>() : governance.AddAuditSink<SecondSink>());

		private FeatureVerbSet Set()
		{
			Action<INetTillerBuilder, string> record = fault == Fault.VerbBeforeTheOpenerRecordsNothing ? static (_, _) => { } : Select;
			Action<INetTillerBuilder>? opener = null;
			if (!WithoutOpener)
			{
				opener = fault switch
				{
					Fault.OpenerAddsAnItem => static builder => _ = builder.ConfigureGovernance(static governance => governance.AddAuditSink<SecondSink>()),
					Fault.OpenerRegistersWithoutRecording => static builder => _ = builder.ConfigureGovernance(static governance => governance.Services.AddSingleton(new object())),
					Fault.OpenerRecordsAFinding => static builder => _ = builder.ConfigureGovernance(static governance => governance.RemoveAuditSink<SecondSink>()),

					// Adds an item and removes it again: what is in force and the findings are as they were, and only the history holds two records more.
					Fault.OpenerAddsAndRemovesAnItem => static builder => _ = builder.ConfigureGovernance(static governance => governance.AddAuditSink<SecondSink>().RemoveAuditSink<SecondSink>()),
					_ => static builder => _ = builder.ConfigureGovernance(static _ => { }),
				};
			}

			return new FeatureVerbSet
			{
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Keys = ["audit-sink.FirstSink", "audit-sink.SecondSink"],
				Use = useVerb ? record : null,
				Add = useVerb ? null : record,
				Configure = opener,
			};
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstSink : RecordingAuditSink;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondSink : RecordingAuditSink;
}
