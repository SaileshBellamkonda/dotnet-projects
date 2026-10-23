// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The feature-verb contract, run against the verbs that NetTiller.Core offers on the seams of the detector, the session factory, the failure classifiers, the governance items, the actor provider, the session write gate and the
/// connection guard, and against a test verb over the public seam of the connect retry policy, which NetTiller.Core has no verb for (the package that brings a policy brings the verb).
/// </summary>
/// <remarks>
/// <para>
/// The first three seams are exclusive for each credential domain, so the scenarios of the <c>Use</c> verbs are run: a selection replaces what the previous selection owned, and the domains select independently. The
/// failure classifiers are an ordered seam of the whole container, so the scenarios of <c>Add</c>, <c>Remove</c> and <c>Update</c> and the one about a container verb on a keyed builder are run. The governance items are a
/// multi seam of the whole container with <c>Add</c> verbs only. A scenario that does not fit a seam is not run for it.
/// </para>
/// <para>
/// The verbs of the actor provider (an exclusive seam of the whole container), the session write gate and the connection guard (multi seams of the whole container, each with both overloads of <c>Add</c> and <c>Remove</c>) run
/// the scenarios that <see cref="FeatureVerbContractScenarios.ContainerSeams"/> lists, each as a test of the same name, and the scenarios of <see cref="FeatureVerbContractScenarios.All"/> that fit them (a selection replaces what
/// the previous one owned, adding the same item twice and removing an absent one change nothing, a verb called from a keyed builder is information); none of them is reported as not applicable.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CoreSeamVerbContractTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static Task RunAsync(IFeatureVerbContractHarness harness, string scenario) => FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct);

	#region The exclusive seams of a credential domain

	/// <summary>
	/// Verifies that a second selection replaces the first on the seams of the detector, the connect retry policy and the session factory, with the registration the first owned.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned() => RunAsync(new ExclusiveSeamsHarness(), "Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned");

	/// <summary>
	/// Verifies that a selection in one credential domain leaves the selection of another alone, on the same three seams.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone() => RunAsync(new ExclusiveSeamsHarness(), "Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone");

	#endregion

	#region The failure classifiers

	/// <summary>
	/// Verifies that adding a classifier again changes nothing.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task AddFailureClassifier_TheSameItemTwice_ChangesNothingTheSecondTime() => RunAsync(new ClassifierHarness(), "Add_TheSameItemTwice_ChangesNothingTheSecondTime");

	/// <summary>
	/// Verifies that removing a classifier that is not there is information.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task RemoveFailureClassifier_OfAnAbsentItem_RecordsInformationNotAProblem() => RunAsync(new ClassifierHarness(), "Remove_OfAnAbsentItem_RecordsInformationNotAProblem");

	/// <summary>
	/// Verifies that an order that lists a classifier that is not there is a problem.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task UpdateFailureClassifierOrder_OfAnAbsentItem_RecordsAProblem() => RunAsync(new ClassifierHarness(), "Update_OfAnAbsentItem_RecordsAProblem");

	/// <summary>
	/// Verifies that the verbs of the classifiers, called from the builder of a credential domain, are information that they apply to every domain.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task FailureClassifierVerbs_FromAKeyedBuilder_RecordInformation() => RunAsync(new ClassifierHarness(), "ContainerVerb_FromAKeyedBuilder_RecordsInformation");

	#endregion

	#region The governance items

	/// <summary>
	/// Verifies that adding a governance item again changes nothing.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task AddGovernanceItem_TheSameItemTwice_ChangesNothingTheSecondTime() => RunAsync(new GovernanceHarness(), "Add_TheSameItemTwice_ChangesNothingTheSecondTime");

	/// <summary>
	/// Verifies that a governance verb called from the builder of a credential domain is information that it applies to every domain.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task GovernanceVerbs_FromAKeyedBuilder_RecordInformation() => RunAsync(new GovernanceHarness(), "ContainerVerb_FromAKeyedBuilder_RecordsInformation");

	#endregion

	#region The verbs of the container seams

	/// <summary>
	/// Verifies that a second actor provider selected replaces the first, with the registration the first owned.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task UseActorProvider_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned() => RunAsync(new ContainerSeamsHarness(), "Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned");

	/// <summary>
	/// Verifies that adding a write gate, or a connection guard, again changes nothing: no second registration, no second record and no problem.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task AddSessionWriteGateAndConnectionGuard_TheSameItemTwice_ChangesNothingTheSecondTime() => RunAsync(new ContainerSeamsHarness(), "Add_TheSameItemTwice_ChangesNothingTheSecondTime");

	/// <summary>
	/// Verifies that removing a write gate, or a connection guard, that was never added is information and not a problem.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task RemoveSessionWriteGateAndConnectionGuard_OfAnAbsentItem_RecordsInformationNotAProblem() => RunAsync(new ContainerSeamsHarness(), "Remove_OfAnAbsentItem_RecordsInformationNotAProblem");

	/// <summary>
	/// Verifies that the verbs of the write gate and of the connection guard, called from the builder of a credential domain, are information that they apply to every domain.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task SessionWriteGateAndConnectionGuardVerbs_FromAKeyedBuilder_RecordInformation() => RunAsync(new ContainerSeamsHarness(), "ContainerVerb_FromAKeyedBuilder_RecordsInformation");

	/// <summary>
	/// Verifies that a second actor provider selected from the same builder replaces the first, the last selection wins in both directions with the registrations of the earlier one dropped, and the replacement is information.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OnAnExclusiveSeamOfTheContainer_FromTheSameBuilder_ReplacesAndRecordsInformation() => RunAsync(new ContainerSeamsHarness(), nameof(Use_OnAnExclusiveSeamOfTheContainer_FromTheSameBuilder_ReplacesAndRecordsInformation));

	/// <summary>
	/// Verifies that an actor provider selected from a second builder, the default one or a keyed one, is reported as a problem and still wins.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OnAnExclusiveSeamOfTheContainer_FromAnotherBuilder_RecordsAProblem() => RunAsync(new ContainerSeamsHarness(), nameof(Use_OnAnExclusiveSeamOfTheContainer_FromAnotherBuilder_RecordsAProblem));

	/// <summary>
	/// Verifies that a write gate or a connection guard added as a type and then as an instance, or the other way round, is the same item and registers once.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_TheSameItemThroughItsOtherOverload_ChangesNothing() => RunAsync(new ContainerSeamsHarness(), nameof(Add_TheSameItemThroughItsOtherOverload_ChangesNothing));

	/// <summary>
	/// Verifies that two write gates, and two connection guards, are in force in the order they were added, whichever comes first.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_TwoItems_AreInForceInTheOrderTheyWereAdded() => RunAsync(new ContainerSeamsHarness(), nameof(Add_TwoItems_AreInForceInTheOrderTheyWereAdded));

	/// <summary>
	/// Verifies that removing a write gate, or a connection guard, that is in force drops its registrations, keeps the other item and lets the removed one be added again.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Remove_OfAnItemInForce_DropsItsRegistrationsAndKeepsTheOthers() => RunAsync(new ContainerSeamsHarness(), nameof(Remove_OfAnItemInForce_DropsItsRegistrationsAndKeepsTheOthers));

	/// <summary>
	/// Verifies that every record and finding of the actor provider, write gate and connection guard verbs carries the assembly name of NetTiller.Core, for the default domain and for a keyed one.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding() => RunAsync(new ContainerSeamsHarness(), nameof(Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding));

	#endregion

	internal const string GATE_KIND = "session-write-gate";

	internal const string GUARD_KIND = "connection-guard";

	// The owner is read from the assembly that declares the verbs and not from the constant the verbs use, so a verb that records another owner is caught.
	private static string CoreOwner => typeof(NetTillerBuilderExtensions).Assembly.GetName().Name!;

	/// <summary>Gets the verb sets of the actor provider, the session write gate and the connection guard, which the tests of the contract suite also break on purpose.</summary>
	/// <value>The three sets: an exclusive seam of the whole container whose verb has two overloads, and two seams of the whole container whose items are added as a type or as an instance and removed by type.</value>
	internal static IReadOnlyList<FeatureVerbSet> ContainerSeamSets { get; } =
	[
		new()
		{
			Seam = FeatureSeams.ACTOR_PROVIDER,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [nameof(FirstActorProvider), nameof(SecondActorProvider)],
			Use = static (builder, key) => _ = key == nameof(FirstActorProvider) ? builder.UseActorProvider<FirstActorProvider>() : builder.UseActorProvider(new SecondActorProvider()),
			Owns = static (services, key, _) => Holds(services, typeof(IActorProvider), kind: null, key),
		},
		new()
		{
			Seam = FeatureSeams.GOVERNANCE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [GATE_KIND + "." + nameof(FirstGate), GATE_KIND + "." + nameof(SecondGate)],
			Add = static (builder, key) => AddGate(builder, key, asInstance: false),
			AddOverload = static (builder, key) => AddGate(builder, key, asInstance: true),
			Remove = static (builder, key) => RemoveGate(builder, key),
			Owns = static (services, key, _) => Holds(services, typeof(ISessionWriteGate), GATE_KIND, key),
		},
		new()
		{
			Seam = FeatureSeams.GOVERNANCE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [GUARD_KIND + "." + nameof(FirstGuard), GUARD_KIND + "." + nameof(SecondGuard)],
			Add = static (builder, key) => AddGuard(builder, key, asInstance: false),
			AddOverload = static (builder, key) => AddGuard(builder, key, asInstance: true),
			Remove = static (builder, key) => RemoveGuard(builder, key),
			Owns = static (services, key, _) => Holds(services, typeof(IConnectionGuard), GUARD_KIND, key),
		},
	];

	private static string? ImplementationName(ServiceDescriptor descriptor) => (descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType())?.Name;

	// The probe of what an item owns: a registration of the service whose implementation carries the name in the key (the key of a gate or a guard is its kind, a dot and the name of its type).
	private static bool Holds(IServiceCollection services, Type serviceType, string? kind, string key) =>
		services.Any(descriptor => descriptor.ServiceType == serviceType
			&& !descriptor.IsKeyedService
			&& string.Equals(kind is null ? ImplementationName(descriptor) : kind + "." + ImplementationName(descriptor), key, StringComparison.Ordinal));

	private static void AddGate(INetTillerBuilder builder, string key, bool asInstance)
	{
		bool first = key.EndsWith(nameof(FirstGate), StringComparison.Ordinal);
		_ = builder.ConfigureGovernance(governance => _ = (first, asInstance) switch
		{
			(true, false) => governance.AddSessionWriteGate<FirstGate>(),
			(true, true) => governance.AddSessionWriteGate(new FirstGate()),
			(false, false) => governance.AddSessionWriteGate<SecondGate>(),
			(false, true) => governance.AddSessionWriteGate(new SecondGate()),
		});
	}

	private static void RemoveGate(INetTillerBuilder builder, string key)
	{
		bool first = key.EndsWith(nameof(FirstGate), StringComparison.Ordinal);
		_ = builder.ConfigureGovernance(governance => _ = first ? governance.RemoveSessionWriteGate<FirstGate>() : governance.RemoveSessionWriteGate<SecondGate>());
	}

	private static void AddGuard(INetTillerBuilder builder, string key, bool asInstance)
	{
		bool first = key.EndsWith(nameof(FirstGuard), StringComparison.Ordinal);
		_ = builder.ConfigureGovernance(governance => _ = (first, asInstance) switch
		{
			(true, false) => governance.AddConnectionGuard<FirstGuard>(),
			(true, true) => governance.AddConnectionGuard(new FirstGuard()),
			(false, false) => governance.AddConnectionGuard<SecondGuard>(),
			(false, true) => governance.AddConnectionGuard(new SecondGuard()),
		});
	}

	private static void RemoveGuard(INetTillerBuilder builder, string key)
	{
		bool first = key.EndsWith(nameof(FirstGuard), StringComparison.Ordinal);
		_ = builder.ConfigureGovernance(governance => _ = first ? governance.RemoveConnectionGuard<FirstGuard>() : governance.RemoveConnectionGuard<SecondGuard>());
	}

	private abstract class HarnessBase : IFeatureVerbContractHarness
	{
		public abstract IReadOnlyList<FeatureVerbSet> VerbSets { get; }

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}

		protected static bool Implements(ServiceDescriptor descriptor, Type serviceType, string key, string? domain)
		{
			if (descriptor.ServiceType != serviceType || descriptor.IsKeyedService == (domain is null))
			{
				return false;
			}

			if (domain is not null && !Equals(descriptor.ServiceKey, domain))
			{
				return false;
			}

			Type? implementation = descriptor.IsKeyedService ? descriptor.KeyedImplementationType : descriptor.ImplementationType;
			return implementation is not null && string.Equals(implementation.Name, key, StringComparison.Ordinal);
		}
	}

	private sealed class ExclusiveSeamsHarness : HarnessBase
	{
		public override IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.DEVICE_TYPE_DETECTOR,
				Scope = FeatureScope.Domain,
				Keys = [nameof(FirstDetector), nameof(SecondDetector)],
				Use = static (builder, key) => _ = key == nameof(FirstDetector) ? builder.UseDeviceTypeDetector<FirstDetector>() : builder.UseDeviceTypeDetector<SecondDetector>(),
				Owns = static (services, key, domain) => services.Any(descriptor => Implements(descriptor, typeof(IDeviceTypeDetector), key, domain)),
			},
			new()
			{
				Seam = FeatureSeams.CONNECT_RETRY_POLICY,
				Scope = FeatureScope.Domain,
				Keys = [nameof(FirstPolicy), nameof(SecondPolicy)],
				Use = static (builder, key) => _ = key == nameof(FirstPolicy) ? builder.UseTestConnectRetryPolicy<FirstPolicy>() : builder.UseTestConnectRetryPolicy<SecondPolicy>(),
				Owns = static (services, key, domain) => services.Any(descriptor => Implements(descriptor, typeof(IConnectRetryPolicy), key, domain)),
			},
			new()
			{
				Seam = FeatureSeams.SESSION_FACTORY,
				Scope = FeatureScope.Domain,
				Keys = [nameof(FirstFactory), nameof(SecondFactory)],
				Use = static (builder, key) => _ = key == nameof(FirstFactory) ? builder.UseSessionFactory<FirstFactory>() : builder.UseSessionFactory<SecondFactory>(),
				Owns = static (services, key, domain) => services.Any(descriptor => Implements(descriptor, typeof(IDeviceSessionFactory), key, domain)),
			},
		];
	}

	private sealed class ClassifierHarness : HarnessBase
	{
		public override IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.FAILURE_CLASSIFIER,
				Scope = FeatureScope.Container,
				Keys = [nameof(FirstClassifier), nameof(SecondClassifier)],
				Add = static (builder, key) => _ = key == nameof(FirstClassifier) ? builder.AddFailureClassifier<FirstClassifier>() : builder.AddFailureClassifier<SecondClassifier>(),
				Remove = static (builder, key) => _ = key == nameof(FirstClassifier) ? builder.RemoveFailureClassifier<FirstClassifier>() : builder.RemoveFailureClassifier<SecondClassifier>(),
				Update = static (builder, key) => _ = builder.UpdateFailureClassifierOrder(key == nameof(FirstClassifier) ? typeof(FirstClassifier) : typeof(SecondClassifier)),
			},
		];
	}

	private sealed class GovernanceHarness : HarnessBase
	{
		public override IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Keys = ["audit-sink." + nameof(FirstSink), "audit-sink." + nameof(SecondSink)],
				Add = static (builder, key) => _ = key.EndsWith(nameof(FirstSink), StringComparison.Ordinal) ? builder.ConfigureGovernance(static governance => governance.AddAuditSink<FirstSink>()) : builder.ConfigureGovernance(static governance => governance.AddAuditSink<SecondSink>()),
			},
		];
	}

	private sealed class ContainerSeamsHarness : HarnessBase
	{
		public override IReadOnlyList<FeatureVerbSet> VerbSets => ContainerSeamSets;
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

	private sealed class FirstGate : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(CommandPolicyDecision.Allow());
	}

	private sealed class SecondGate : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(CommandPolicyDecision.Allow());
	}

	private sealed class FirstGuard : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}

	private sealed class SecondGuard : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstDetector : IDeviceTypeDetector
	{
		public Task<DeviceTypeDetectionResult> DetectAsync(DeviceSession session, string? hintedDeviceType, DeviceTypeDetectionOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondDetector : IDeviceTypeDetector
	{
		public Task<DeviceTypeDetectionResult> DetectAsync(DeviceSession session, string? hintedDeviceType, DeviceTypeDetectionOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstPolicy : IConnectRetryPolicy
	{
		public int MaxAttempts => 1;

		public bool IsTransient(Exception exception) => false;

		public TimeSpan DelayAfter(int attempt, Exception failure) => TimeSpan.Zero;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondPolicy : IConnectRetryPolicy
	{
		public int MaxAttempts => 1;

		public bool IsTransient(Exception exception) => false;

		public TimeSpan DelayAfter(int attempt, Exception failure) => TimeSpan.Zero;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstFactory : IDeviceSessionFactory
	{
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondFactory : IDeviceSessionFactory
	{
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => null;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => null;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstSink : IAuditSink
	{
		public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondSink : IAuditSink
	{
		public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}
}
