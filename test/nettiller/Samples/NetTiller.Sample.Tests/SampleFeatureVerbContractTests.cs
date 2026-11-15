// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The feature-verb contract of NetTiller.TestKit, run against the verbs of the sample the way a package outside the product runs it: on the session protocol (an exclusive seam of each credential domain, selected by
/// <c>UseSampleProtocol</c>) and on the governance items (a seam of the whole container, added by <c>AddSampleAuditSink</c>, <c>AddSampleApprovalHook</c> and <c>AddSampleCommandPolicy</c>, and, as a set of their own because
/// the core verbs that they call record them under their own keys, by <c>AddSampleWriteGate</c> and <c>AddSampleConnectionGuard</c>, each with a second gate or guard of the tests, because a set needs two items). It runs
/// them too on the transcript sink of a credential domain (<c>AddSampleTranscriptSink</c>, next to a second sink that the core verb adds) and on the inventory source (<c>AddSampleInventorySource</c>, next to a second source of
/// the tests that the core verb adds), and the verb that opens the governance scope (the scenario of <see cref="FeatureVerbContractScenarios.ScopeOpeners"/>).
/// </summary>
/// <remarks>
/// <para>
/// The scenarios that fit the verbs are run: a selection replaces the previous one and drops what it owned, the domains select independently, adding the same item twice changes nothing, a verb of the whole container called
/// from the builder of a credential domain is reported as information, and removing an item that is not there is information too. The sample has no verb of its own to remove an item (it is switched off by not calling a verb), so
/// the sets of the write gate and of the connection guard, one set for each, remove with the verbs of the core, as a host does. The scenario about <c>Update</c> needs a verb that the sample does not offer, so it is not run, as the protocol contract
/// of the SSH package leaves out what its verbs do not fit. The verbs of the sample that no set lists are the decoders, the configuration rules, the template provider and the driver with its port-state profile and command set:
/// the decoders go through the core verb whose cells the matrix of the core lists as documented behaviour, and the others add one item each, so a set cannot have the two items it needs.
/// </para>
/// <para>
/// The scenarios of the seams of the whole container (<see cref="FeatureVerbContractScenarios.ContainerSeams"/>) run too, each as a test of the same name: the actor provider of the core selected over the sample, the write gate and the
/// connection guard of the sample added as a type and as an instance, in order and removed, and the owner that the verbs of the sample and of the core record.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SampleFeatureVerbContractTests
{
	private const string OTHER_PROTOCOL = "sample-other";

	private const string GATE_KIND = "session-write-gate";

	private const string GUARD_KIND = "connection-guard";

	private const string TRANSCRIPT_SINK_KIND = "transcript-sink";

	// The core verbs that the gate and the guard of the sample call record them under these keys: the kind of the item and the name of its type. The second item of each set is a gate or a guard of the tests, added with the
	// core verb, because a set needs two items of one kind.
	private const string WRITE_GATE_KEY = GATE_KIND + "." + nameof(LoopbackWriteGate);

	private const string OTHER_WRITE_GATE_KEY = GATE_KIND + "." + nameof(OtherWriteGate);

	private const string CONNECTION_GUARD_KEY = GUARD_KIND + "." + nameof(LoopbackConnectionGuard);

	private const string OTHER_CONNECTION_GUARD_KEY = GUARD_KIND + "." + nameof(OtherConnectionGuard);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// The verbs of the core record their own assembly, also when the sample calls them.
	private static string CoreOwner => typeof(NetTillerBuilderExtensions).Assembly.GetName().Name!;

	private static Task RunAsync(string scenario) => FeatureVerbContractScenarios.Find(scenario).RunAsync(new SampleFeatureVerbHarness(), Ct);

	/// <summary>
	/// Verifies that selecting another protocol after the sample transport replaces it and drops its registrations.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned() => RunAsync("Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned");

	/// <summary>
	/// Verifies that a selection in one credential domain leaves the selection of another alone.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone() => RunAsync("Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone");

	/// <summary>
	/// Verifies that adding the audit sink, the command policy, the write gate, the connection guard, the transcript sink and the inventory source twice changes nothing the second time.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_TheSameItemTwice_ChangesNothingTheSecondTime() => RunAsync("Add_TheSameItemTwice_ChangesNothingTheSecondTime");

	/// <summary>
	/// Verifies that a governance verb called from the builder of a credential domain says that it applies to every domain.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task ContainerVerb_FromAKeyedBuilder_RecordsInformation() => RunAsync("ContainerVerb_FromAKeyedBuilder_RecordsInformation");

	/// <summary>
	/// Verifies, by a fixed list, which verbs of the sample meet the scenarios: the protocol, the audit sink, the approval hook, the command policy, the write gate, the connection guard, the transcript sink and the
	/// inventory source (each next to a second item that a verb of the core or of the tests adds, because a set needs two items). The decoders, the line rules, the template provider and the driver of the sample are not in the
	/// list (see the remarks of the class).
	/// </summary>
	[Fact]
	public void VerbSets_NameTheKeysOfTheSampleVerbsThatMeetTheScenarios()
	{
		// Arrange
		string[] keys = [.. new SampleFeatureVerbHarness().VerbSets.SelectMany(static set => set.Keys)];

		// Assert
		Assert.Equal(
			[
				"sample",
				"sample-other",
				"sample-audit",
				"sample-approval",
				"session-write-gate.LoopbackWriteGate",
				"session-write-gate.OtherWriteGate",
				"connection-guard.LoopbackConnectionGuard",
				"connection-guard.OtherConnectionGuard",
				"sample-policy",
				"sample-audit",
				"sample-transcripts",
				"transcript-sink.OtherTranscriptSink",
				"loopback",
				"beta",
				"FirstActorProvider",
				"SecondActorProvider",
			],
			keys);
	}

	/// <summary>
	/// Verifies that the verb that opens the governance scope of the sample, called with a callback that does nothing, changes nothing in the feature log.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Configure_WithAnEmptyCallback_LeavesTheFeatureLogUnchanged() => RunAsync(nameof(Configure_WithAnEmptyCallback_LeavesTheFeatureLogUnchanged));

	/// <summary>
	/// Verifies that the sample runs every scenario of the verbs that open a scope builder as a test of the same name, so a scenario added to the list without a test fails here.
	/// </summary>
	[Fact]
	public void ScopeOpenerScenarios_AreRunByTheSample_UnderTheirOwnNames()
	{
		// Arrange
		string[] scenarios = [.. FeatureVerbContractScenarios.ScopeOpeners.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Act
		string[] tests =
		[
			.. typeof(SampleFeatureVerbContractTests).GetMethods()
				.Where(static method => method.GetCustomAttributes(typeof(FactAttribute), inherit: false).Length > 0)
				.Select(static method => method.Name)
				.Intersect(scenarios, StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(["Configure_WithAnEmptyCallback_LeavesTheFeatureLogUnchanged"], scenarios);
		Assert.Equal(scenarios, tests);
	}

	/// <summary>
	/// Verifies that removing the write gate or the connection guard that was never added is information, not a problem.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Remove_OfAnAbsentItem_RecordsInformationNotAProblem() => RunAsync(nameof(Remove_OfAnAbsentItem_RecordsInformationNotAProblem));

	/// <summary>
	/// Verifies that an actor provider selected from the same builder over the sample replaces the first, the last selection wins in both directions, and the replacement is information.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OnAnExclusiveSeamOfTheContainer_FromTheSameBuilder_ReplacesAndRecordsInformation() => RunAsync(nameof(Use_OnAnExclusiveSeamOfTheContainer_FromTheSameBuilder_ReplacesAndRecordsInformation));

	/// <summary>
	/// Verifies that an actor provider selected from a second builder over the sample is reported as a problem and still wins.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OnAnExclusiveSeamOfTheContainer_FromAnotherBuilder_RecordsAProblem() => RunAsync(nameof(Use_OnAnExclusiveSeamOfTheContainer_FromAnotherBuilder_RecordsAProblem));

	/// <summary>
	/// Verifies that the write gate and the connection guard of the sample, added as a type and then as an instance or the other way round, are the same item and register once.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_TheSameItemThroughItsOtherOverload_ChangesNothing() => RunAsync(nameof(Add_TheSameItemThroughItsOtherOverload_ChangesNothing));

	/// <summary>
	/// Verifies that the governance items of the sample are in force in the order they were added, whichever comes first.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_TwoItems_AreInForceInTheOrderTheyWereAdded() => RunAsync(nameof(Add_TwoItems_AreInForceInTheOrderTheyWereAdded));

	/// <summary>
	/// Verifies that removing the write gate, or the connection guard, of the sample drops its registrations, keeps the other and lets it be added again.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Remove_OfAnItemInForce_DropsItsRegistrationsAndKeepsTheOthers() => RunAsync(nameof(Remove_OfAnItemInForce_DropsItsRegistrationsAndKeepsTheOthers));

	/// <summary>
	/// Verifies that every record and finding of the sample verbs carries the owner of the sample, and that of the core verbs the sample calls carries the owner of the core.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding() => RunAsync(nameof(Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding));

	/// <summary>
	/// Verifies that the sample runs every scenario of the container seams as a test of the same name, so a scenario added to the list without a test fails here.
	/// </summary>
	[Fact]
	public void ContainerSeamScenarios_AreRunByTheSample_UnderTheirOwnNames()
	{
		// Arrange
		string[] scenarios = [.. FeatureVerbContractScenarios.ContainerSeams.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Act
		string[] tests =
		[
			.. typeof(SampleFeatureVerbContractTests).GetMethods()
				.Where(static method => method.GetCustomAttributes(typeof(FactAttribute), inherit: false).Length > 0)
				.Select(static method => method.Name)
				.Intersect(scenarios, StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(scenarios, tests);
	}

	/// <summary>Gets the names of the scenarios of what a package does besides calling verbs.</summary>
	/// <value>The name of the log-block scenario.</value>
	public static TheoryData<string> PackageSeamScenarios => [.. FeatureVerbContractScenarios.PackageSeams.Select(static scenario => scenario.Name)];

	/// <summary>
	/// Verifies that the scenario of what goes with the verbs of a seam (a log block) is not applicable to the sample, which lists no block: it is reported as not applicable and not passed, so a sample that starts to reserve a block must list a
	/// set for it here.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(PackageSeamScenarios))]
	public async Task PackageSeamScenario_OnTheSample_IsNotApplicable(string scenario)
	{
		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(new SampleFeatureVerbHarness(), Ct));

		// Assert
		_ = Assert.IsType<ContractNotApplicableException>(failure);
	}

	private sealed class SampleFeatureVerbHarness : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.SESSION_PROTOCOL,
				Scope = FeatureScope.Domain,
				Owner = SampleNames.OWNER,
				Keys = [SampleTransportFactory.TRANSPORT_NAME, OTHER_PROTOCOL],
				Use = static (builder, key) => _ = string.Equals(key, SampleTransportFactory.TRANSPORT_NAME, StringComparison.Ordinal)
					? builder.UseSampleProtocol()
					: builder.UseCustomProtocol(SampleNames.OWNER, TransportDescriptor.ForCustom(key), new SampleTransportFactory(new LoopbackDevice())),
				Owns = static (services, key, domain) => HoldsFactory(services, key, domain),
			},
			new()
			{
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Owner = SampleNames.OWNER,
				Keys = [SampleNames.AUDIT_SINK_KEY, SampleNames.APPROVAL_HOOK_KEY],
				Configure = static builder => _ = builder.ConfigureGovernance(static _ => { }),
				Add = static (builder, key) => _ = builder.ConfigureGovernance(scope => _ = string.Equals(key, SampleNames.AUDIT_SINK_KEY, StringComparison.Ordinal)
					? scope.AddSampleAuditSink(new RecordingAuditSink())
					: scope.AddSampleApprovalHook(new RecordingApprovalHook())),
			},
			new()
			{
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Owner = CoreOwner,
				Keys = [WRITE_GATE_KEY, OTHER_WRITE_GATE_KEY],
				Configure = static builder => _ = builder.ConfigureGovernance(static _ => { }),
				Add = static (builder, key) => _ = builder.ConfigureGovernance(scope => _ = string.Equals(key, WRITE_GATE_KEY, StringComparison.Ordinal)
					? scope.AddSampleWriteGate()
					: scope.AddSessionWriteGate<OtherWriteGate>()),
				AddOverload = static (builder, key) => _ = builder.ConfigureGovernance(scope => _ = string.Equals(key, WRITE_GATE_KEY, StringComparison.Ordinal)
					? scope.AddSessionWriteGate(new LoopbackWriteGate())
					: scope.AddSessionWriteGate(new OtherWriteGate())),
				Remove = static (builder, key) => _ = builder.ConfigureGovernance(scope => _ = string.Equals(key, WRITE_GATE_KEY, StringComparison.Ordinal)
					? scope.RemoveSessionWriteGate<LoopbackWriteGate>()
					: scope.RemoveSessionWriteGate<OtherWriteGate>()),
				Owns = static (services, key, _) => Holds(services, typeof(ISessionWriteGate), GATE_KIND, key),
			},
			new()
			{
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Owner = CoreOwner,
				Keys = [CONNECTION_GUARD_KEY, OTHER_CONNECTION_GUARD_KEY],
				Configure = static builder => _ = builder.ConfigureGovernance(static _ => { }),
				Add = static (builder, key) => _ = builder.ConfigureGovernance(scope => _ = string.Equals(key, CONNECTION_GUARD_KEY, StringComparison.Ordinal)
					? scope.AddSampleConnectionGuard()
					: scope.AddConnectionGuard<OtherConnectionGuard>()),
				AddOverload = static (builder, key) => _ = builder.ConfigureGovernance(scope => _ = string.Equals(key, CONNECTION_GUARD_KEY, StringComparison.Ordinal)
					? scope.AddConnectionGuard(new LoopbackConnectionGuard())
					: scope.AddConnectionGuard(new OtherConnectionGuard())),
				Remove = static (builder, key) => _ = builder.ConfigureGovernance(scope => _ = string.Equals(key, CONNECTION_GUARD_KEY, StringComparison.Ordinal)
					? scope.RemoveConnectionGuard<LoopbackConnectionGuard>()
					: scope.RemoveConnectionGuard<OtherConnectionGuard>()),
				Owns = static (services, key, _) => Holds(services, typeof(IConnectionGuard), GUARD_KIND, key),
			},
			new()
			{
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Owner = SampleNames.OWNER,
				Keys = [SampleNames.COMMAND_POLICY_KEY, SampleNames.AUDIT_SINK_KEY],
				Configure = static builder => _ = builder.ConfigureGovernance(static _ => { }),
				Add = static (builder, key) => _ = builder.ConfigureGovernance(scope => _ = string.Equals(key, SampleNames.COMMAND_POLICY_KEY, StringComparison.Ordinal)
					? scope.AddSampleCommandPolicy()
					: scope.AddSampleAuditSink(new RecordingAuditSink())),
			},
			new()
			{
				// The sink of the sample records under the owner of the sample and the other sink, added with the core verb, under the core, so the set names no owner.
				Seam = FeatureSeams.TRANSCRIPT_SINK,
				Scope = FeatureScope.Domain,
				Keys = [SampleNames.TRANSCRIPT_SINK_KEY, TRANSCRIPT_SINK_KIND + "." + nameof(OtherTranscriptSink)],
				Configure = static builder => _ = builder.ConfigureObservability(static _ => { }),
				Add = static (builder, key) => _ = builder.ConfigureObservability(scope => _ = string.Equals(key, SampleNames.TRANSCRIPT_SINK_KEY, StringComparison.Ordinal)
					? scope.AddSampleTranscriptSink(new RecordingTranscriptSink())
					: scope.AddTranscriptSink<OtherTranscriptSink>()),
			},
			new()
			{
				// The inventory source of the sample and the one of the tests, which a host adds with the core verb, so the set names no owner.
				Seam = FeatureSeams.INVENTORY_SOURCE,
				Scope = FeatureScope.Container,
				Keys = [SampleNames.INVENTORY_SOURCE_KEY, BetaInventorySource.SOURCE_NAME],
				Configure = static builder => _ = builder.ConfigureState(static _ => { }),
				Add = static (builder, key) => _ = string.Equals(key, SampleNames.INVENTORY_SOURCE_KEY, StringComparison.Ordinal)
					? builder.AddSampleInventorySource()
					: builder.ConfigureState(state => state.AddInventorySource(new BetaInventorySource())),
			},
			new()
			{
				Seam = FeatureSeams.ACTOR_PROVIDER,
				Scope = FeatureScope.Container,
				Owner = CoreOwner,
				Keys = [nameof(FirstActorProvider), nameof(SecondActorProvider)],
				Use = static (builder, key) => _ = string.Equals(key, nameof(FirstActorProvider), StringComparison.Ordinal) ? builder.UseActorProvider<FirstActorProvider>() : builder.UseActorProvider(new SecondActorProvider()),
				Owns = static (services, key, _) => services.Any(descriptor => descriptor.ServiceType == typeof(IActorProvider)
					&& !descriptor.IsKeyedService
					&& string.Equals((descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType())?.Name, key, StringComparison.Ordinal)),
			},
		];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}

		// The probe of what a gate or a guard owns: a registration of the service whose implementation carries the name in the key (the kind of the item, a dot and the name of its type).
		private static bool Holds(IServiceCollection services, Type serviceType, string kind, string key) =>
			services.Any(descriptor => descriptor.ServiceType == serviceType
				&& !descriptor.IsKeyedService
				&& string.Equals(kind + "." + (descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType())?.Name, key, StringComparison.Ordinal));

		// A protocol owns the factory of the domain that carries its name: an unkeyed factory for the default domain, a factory under the service key for a keyed one.
		private static bool HoldsFactory(IServiceCollection services, string key, string? domain) =>
			services.Any(descriptor => descriptor.ServiceType == typeof(IDeviceTransportFactory)
				&& descriptor.IsKeyedService == (domain is not null)
				&& (domain is null || string.Equals(descriptor.ServiceKey as string, domain, StringComparison.Ordinal))
				&& (descriptor.IsKeyedService ? descriptor.KeyedImplementationInstance : descriptor.ImplementationInstance) is IDeviceTransportFactory factory
				&& string.Equals(factory.Name, key, StringComparison.OrdinalIgnoreCase));
	}

	private sealed class OtherWriteGate : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(CommandPolicyDecision.Allow());
	}

	private sealed class OtherConnectionGuard : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class OtherTranscriptSink : ISessionTranscriptSink
	{
		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	private sealed class BetaInventorySource : IDeviceInventorySource
	{
		public const string SOURCE_NAME = "beta";

		public string Name => SOURCE_NAME;

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.CompletedTask.ConfigureAwait(false);
			yield break;
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstActorProvider : IActorProvider
	{
		public OperationActor? GetActor() => new("first-account");
	}

	private sealed class SecondActorProvider : IActorProvider
	{
		public OperationActor? GetActor() => new("second-account");
	}
}
