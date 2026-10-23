// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Parsing;
using GoldBull.NetTiller.Core.State;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// The pairs of verbs of NetTiller.Core, each with the verb set that the feature-verb scenarios call: every verb the pair has (use, add, add through the other overload, remove, update), the call that opens the scope builder of
/// its seam, the owner it records and, where the registrations are easy to tell, the probe of what an item owns.
/// </summary>
/// <remarks>
/// <para>
/// A pair is one seam of a scope builder or of the root builder, for example the audit sinks of the governance scope or the credential provider of the root builder. The sets are written once here and run against every scenario
/// of the contract by <see cref="FeatureVerbPairMatrixTests"/>, so a pair is held to every clause that its verbs fit and not to the few that a test class of its own picked.
/// </para>
/// </remarks>
internal static class FeatureVerbPairs
{
	/// <summary>The owner that the verbs of the core record, read from the assembly that declares them and not from the constant the verbs use, so that a verb that records another owner is caught.</summary>
	internal static string CoreOwner => typeof(NetTillerBuilderExtensions).Assembly.GetName().Name!;

	private static readonly VolatileLineRule _firstVolatile = new(@"^! first \d+$", "acme_os", "AcmeOS prints a first counter.");

	private static readonly VolatileLineRule _secondVolatile = new(@"^! second \d+$", "acme_os", "AcmeOS prints a second counter.");

	private static readonly SecretLineRule _firstSecret = new(@"^\s*first\s+(?<secret>\S+)\s*$", "AcmeOS prints a first secret.");

	private static readonly SecretLineRule _secondSecret = new(@"^\s*second\s+(?<secret>\S+)\s*$", "AcmeOS prints a second secret.");

	private static readonly StatefulSecretLineRule _firstStateful = new("first-rule", static () => new IdleScan());

	private static readonly StatefulSecretLineRule _secondStateful = new("second-rule", static () => new IdleScan());

	private static readonly FamilyVolatileLineRule _firstFamilyVolatile = new(ConfigFamilyId.FromName("probe_os"), @"^! first \d+$", "A first counter.");

	private static readonly FamilyVolatileLineRule _secondFamilyVolatile = new(ConfigFamilyId.FromName("probe_os"), @"^! second \d+$", "A second counter.");

	private static readonly DetectionSignature _firstSignature = new() { Command = "show version", Pattern = "Acme OS", Priority = 90 };

	private static readonly DetectionSignature _secondSignature = new() { Command = "show version", Pattern = "Beta OS", Priority = 80 };

	private static readonly FrozenDictionary<string, PlainCommandSet> _commandSets = new Dictionary<string, PlainCommandSet>(StringComparer.Ordinal)
	{
		["command-set.acme_files"] = new PlainCommandSet("acme_files"),
		["command-set.beta_files"] = new PlainCommandSet("beta_files"),
	}.ToFrozenDictionary(StringComparer.Ordinal);

	private static readonly FrozenDictionary<string, NamedInventorySource> _inventories = new Dictionary<string, NamedInventorySource>(StringComparer.Ordinal)
	{
		["alpha"] = new NamedInventorySource("alpha"),
		["beta"] = new NamedInventorySource("beta"),
	}.ToFrozenDictionary(StringComparer.Ordinal);

	/// <summary>Gets the names of the pairs, in the order of the scope builders.</summary>
	/// <value>The names.</value>
	internal static IReadOnlyList<string> Names { get; } =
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
	];

	/// <summary>Gets the verb set of a pair.</summary>
	/// <param name="pair">The name of the pair, one of <see cref="Names"/>.</param>
	/// <returns>The set.</returns>
	/// <exception cref="ArgumentOutOfRangeException">There is no pair of that name.</exception>
	internal static FeatureVerbSet Set(string pair) => pair switch
	{
		"audit-sink" => new FeatureVerbSet
		{
			Seam = FeatureSeams.GOVERNANCE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = ["audit-sink.FirstAuditSink", "audit-sink.SecondAuditSink"],
			Add = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.AddAuditSink<FirstAuditSink>() : governance.AddAuditSink<SecondAuditSink>()),
			AddOverload = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.AddAuditSink(new FirstAuditSink()) : governance.AddAuditSink(new SecondAuditSink())),
			Remove = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.RemoveAuditSink<FirstAuditSink>() : governance.RemoveAuditSink<SecondAuditSink>()),
			Owns = static (services, key, _) => Holds(services, typeof(IAuditSink), "audit-sink", key),
			Configure = static builder => _ = builder.ConfigureGovernance(static _ => { }),
		},
		"approval-hook" => new FeatureVerbSet
		{
			Seam = FeatureSeams.GOVERNANCE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = ["approval-hook.FirstApprovalHook", "approval-hook.SecondApprovalHook"],
			Add = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.AddApprovalHook<FirstApprovalHook>() : governance.AddApprovalHook<SecondApprovalHook>()),
			AddOverload = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.AddApprovalHook(new FirstApprovalHook()) : governance.AddApprovalHook(new SecondApprovalHook())),
			Remove = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.RemoveApprovalHook<FirstApprovalHook>() : governance.RemoveApprovalHook<SecondApprovalHook>()),
			Owns = static (services, key, _) => Holds(services, typeof(IApprovalHook), "approval-hook", key),
			Configure = static builder => _ = builder.ConfigureGovernance(static _ => { }),
		},
		"command-policy" => new FeatureVerbSet
		{
			Seam = FeatureSeams.GOVERNANCE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = ["command-policy.FirstCommandPolicy", "command-policy.SecondCommandPolicy"],
			Add = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.AddCommandPolicy<FirstCommandPolicy>() : governance.AddCommandPolicy<SecondCommandPolicy>()),
			AddOverload = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.AddCommandPolicy(new FirstCommandPolicy()) : governance.AddCommandPolicy(new SecondCommandPolicy())),
			Remove = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.RemoveCommandPolicy<FirstCommandPolicy>() : governance.RemoveCommandPolicy<SecondCommandPolicy>()),
			Owns = static (services, key, _) => Holds(services, typeof(ICommandPolicy), "command-policy", key),
			Configure = static builder => _ = builder.ConfigureGovernance(static _ => { }),
		},
		"operation-filter" => new FeatureVerbSet
		{
			Seam = FeatureSeams.GOVERNANCE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = ["operation-filter.FirstFilter", "operation-filter.SecondFilter"],
			Add = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.AddOperationFilter<FirstFilter>() : governance.AddOperationFilter<SecondFilter>()),
			Remove = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.RemoveOperationFilter<FirstFilter>() : governance.RemoveOperationFilter<SecondFilter>()),
			Owns = static (services, key, _) => Holds(services, typeof(INetTillerOperationFilter), "operation-filter", key),
			Configure = static builder => _ = builder.ConfigureGovernance(static _ => { }),
		},
		"volatile-line" => new FeatureVerbSet
		{
			Seam = FeatureSeams.CONFIG_RULE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [ConfigBuilderExtensions.VolatileRuleKey(_firstVolatile), ConfigBuilderExtensions.VolatileRuleKey(_secondVolatile)],
			Add = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.AddVolatileLineRule(VolatileOf(key))),
			Remove = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.RemoveVolatileLineRule(VolatileOf(key))),
			Configure = static builder => _ = builder.ConfigureConfigRules(static _ => { }),
		},
		"secret-line" => new FeatureVerbSet
		{
			Seam = FeatureSeams.CONFIG_RULE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [ConfigBuilderExtensions.SecretRuleKey(_firstSecret), ConfigBuilderExtensions.SecretRuleKey(_secondSecret)],
			Add = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(SecretOf(key))),
			Remove = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.RemoveSecretLineRule(SecretOf(key))),
			Configure = static builder => _ = builder.ConfigureConfigRules(static _ => { }),
		},
		"stateful-secret-line" => new FeatureVerbSet
		{
			Seam = FeatureSeams.CONFIG_RULE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [ConfigBuilderExtensions.StatefulRuleKey(_firstStateful), ConfigBuilderExtensions.StatefulRuleKey(_secondStateful)],
			Add = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.AddStatefulSecretLineRule(string.Equals(key, ConfigBuilderExtensions.StatefulRuleKey(_firstStateful), StringComparison.Ordinal) ? _firstStateful : _secondStateful)),
			Remove = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.RemoveStatefulSecretLineRule(string.Equals(key, ConfigBuilderExtensions.StatefulRuleKey(_firstStateful), StringComparison.Ordinal) ? _firstStateful : _secondStateful)),
			Configure = static builder => _ = builder.ConfigureConfigRules(static _ => { }),
		},
		"family-volatile-line" => new FeatureVerbSet
		{
			Seam = FeatureSeams.CONFIG_RULE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [ConfigBuilderExtensions.FamilyVolatileRuleKey(_firstFamilyVolatile), ConfigBuilderExtensions.FamilyVolatileRuleKey(_secondFamilyVolatile)],
			Add = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(string.Equals(key, ConfigBuilderExtensions.FamilyVolatileRuleKey(_firstFamilyVolatile), StringComparison.Ordinal) ? _firstFamilyVolatile : _secondFamilyVolatile)),
			Remove = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.RemoveFamilyVolatileLineRule(string.Equals(key, ConfigBuilderExtensions.FamilyVolatileRuleKey(_firstFamilyVolatile), StringComparison.Ordinal) ? _firstFamilyVolatile : _secondFamilyVolatile)),
			Configure = static builder => _ = builder.ConfigureConfigRules(static _ => { }),
		},
		"family-name" => new FeatureVerbSet
		{
			Seam = FeatureSeams.CONFIG_RULE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [ConfigBuilderExtensions.FamilySwitchKey("first_device", isPrefix: false), ConfigBuilderExtensions.FamilySwitchKey("second_device", isPrefix: false)],
			Add = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.AddConfigFamilyName(string.Equals(key, ConfigBuilderExtensions.FamilySwitchKey("first_device", isPrefix: false), StringComparison.Ordinal) ? "first_device" : "second_device", ConfigFamilyId.FromName("probe_os"))),
			Configure = static builder => _ = builder.ConfigureConfigRules(static _ => { }),
		},
		"family-prefix" => new FeatureVerbSet
		{
			Seam = FeatureSeams.CONFIG_RULE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [ConfigBuilderExtensions.FamilySwitchKey("first-", isPrefix: true), ConfigBuilderExtensions.FamilySwitchKey("second-", isPrefix: true)],
			Add = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.AddConfigFamilyPrefix(string.Equals(key, ConfigBuilderExtensions.FamilySwitchKey("first-", isPrefix: true), StringComparison.Ordinal) ? "first-" : "second-", ConfigFamilyId.FromName("probe_os"))),
			Configure = static builder => _ = builder.ConfigureConfigRules(static _ => { }),
		},
		"state-source" => new FeatureVerbSet
		{
			Seam = FeatureSeams.STATE_SOURCE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [nameof(FirstStateSource), nameof(SecondStateSource)],
			Add = static (builder, key) => _ = builder.ConfigureState(state => _ = IsFirst(key) ? state.AddStateSource<FirstStateSource>() : state.AddStateSource<SecondStateSource>()),
			Remove = static (builder, key) => _ = builder.ConfigureState(state => _ = IsFirst(key) ? state.RemoveStateSource<FirstStateSource>() : state.RemoveStateSource<SecondStateSource>()),
			Update = static (builder, key) => _ = builder.ConfigureState(state => state.UpdateStateSourceOrder("cisco_ios", key)),
			Configure = static builder => _ = builder.ConfigureState(static _ => { }),
		},
		"inventory-source" => new FeatureVerbSet
		{
			Seam = FeatureSeams.INVENTORY_SOURCE,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = ["alpha", "beta"],
			Add = static (builder, key) => _ = builder.ConfigureState(state => state.AddInventorySource(_inventories[key])),
			Remove = static (builder, key) => _ = builder.ConfigureState(state => state.RemoveInventorySource(_inventories[key])),
			Configure = static builder => _ = builder.ConfigureState(static _ => { }),
		},
		"transcript-sink" => new FeatureVerbSet
		{
			Seam = FeatureSeams.TRANSCRIPT_SINK,
			Scope = FeatureScope.Domain,
			Owner = CoreOwner,
			Keys = ["transcript-sink.FirstTranscriptSink", "transcript-sink.SecondTranscriptSink"],
			Add = static (builder, key) => _ = builder.ConfigureObservability(observability => _ = IsFirst(key) ? observability.AddTranscriptSink<FirstTranscriptSink>() : observability.AddTranscriptSink<SecondTranscriptSink>()),
			AddOverload = static (builder, key) => _ = builder.ConfigureObservability(observability => _ = IsFirst(key) ? observability.AddTranscriptSink(new FirstTranscriptSink()) : observability.AddTranscriptSink(new SecondTranscriptSink())),
			Remove = static (builder, key) => _ = builder.ConfigureObservability(observability => _ = IsFirst(key) ? observability.RemoveTranscriptSink<FirstTranscriptSink>() : observability.RemoveTranscriptSink<SecondTranscriptSink>()),
			Configure = static builder => _ = builder.ConfigureObservability(static _ => { }),
		},
		"capability-provider" => new FeatureVerbSet
		{
			Seam = FeatureSeams.CAPABILITY_PROVIDER,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = ["FacilityOne.FirstFacilityProvider", "FacilityTwo.SecondFacilityProvider"],
			Add = static (builder, key) => _ = builder.ConfigureCapabilities(capabilities => _ = IsFirst(key) ? capabilities.AddCapabilityProvider<FacilityOne, FirstFacilityProvider>() : capabilities.AddCapabilityProvider<FacilityTwo, SecondFacilityProvider>()),
			Configure = static builder => _ = builder.ConfigureCapabilities(static _ => { }),
		},
		"structured-parser" => new FeatureVerbSet
		{
			Seam = FeatureSeams.STRUCTURED_PARSER,
			Scope = FeatureScope.Domain,
			Owner = CoreOwner,
			Keys = [nameof(FirstParser), nameof(SecondParser)],
			Add = static (builder, key) => _ = IsFirst(key) ? builder.AddStructuredOutputParser<FirstParser>() : builder.AddStructuredOutputParser<SecondParser>(),
			Remove = static (builder, key) => _ = IsFirst(key) ? builder.RemoveStructuredOutputParser<FirstParser>() : builder.RemoveStructuredOutputParser<SecondParser>(),
		},
		"credential-provider" => new FeatureVerbSet
		{
			Seam = FeatureSeams.CREDENTIAL_PROVIDER,
			Scope = FeatureScope.Domain,
			Owner = CoreOwner,
			Keys = [nameof(FirstCredentialProvider), nameof(SecondCredentialProvider)],
			Use = static (builder, key) => _ = IsFirst(key) ? builder.UseCredentialProvider<FirstCredentialProvider>() : builder.UseCredentialProvider<SecondCredentialProvider>(),
			Owns = static (services, key, domain) => services.Any(descriptor => Implements(descriptor, typeof(IDeviceCredentialProvider), key, domain)),
		},
		"device-type-detector" => new FeatureVerbSet
		{
			Seam = FeatureSeams.DEVICE_TYPE_DETECTOR,
			Scope = FeatureScope.Domain,
			Owner = CoreOwner,
			Keys = [nameof(FirstDetector), nameof(SecondDetector)],
			Use = static (builder, key) => _ = IsFirst(key) ? builder.UseDeviceTypeDetector<FirstDetector>() : builder.UseDeviceTypeDetector<SecondDetector>(),
			Owns = static (services, key, domain) => services.Any(descriptor => Implements(descriptor, typeof(IDeviceTypeDetector), key, domain)),
		},
		"session-factory" => new FeatureVerbSet
		{
			Seam = FeatureSeams.SESSION_FACTORY,
			Scope = FeatureScope.Domain,
			Owner = CoreOwner,
			Keys = [nameof(FirstFactory), nameof(SecondFactory)],
			Use = static (builder, key) => _ = IsFirst(key) ? builder.UseSessionFactory<FirstFactory>() : builder.UseSessionFactory<SecondFactory>(),
			Owns = static (services, key, domain) => services.Any(descriptor => Implements(descriptor, typeof(IDeviceSessionFactory), key, domain)),
		},
		"failure-classifier" => new FeatureVerbSet
		{
			Seam = FeatureSeams.FAILURE_CLASSIFIER,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [nameof(FirstClassifier), nameof(SecondClassifier)],
			Add = static (builder, key) => _ = IsFirst(key) ? builder.AddFailureClassifier<FirstClassifier>() : builder.AddFailureClassifier<SecondClassifier>(),
			Remove = static (builder, key) => _ = IsFirst(key) ? builder.RemoveFailureClassifier<FirstClassifier>() : builder.RemoveFailureClassifier<SecondClassifier>(),
			Update = static (builder, key) => _ = builder.UpdateFailureClassifierOrder(IsFirst(key) ? typeof(FirstClassifier) : typeof(SecondClassifier)),
		},
		"secret-decoder" => new FeatureVerbSet
		{
			// The log names a decoder that was added by its type, and removal is by scheme, so this pair has the verbs that add a decoder by type and by instance and no remover: the removal by scheme has a set of its own in the scope tests.
			Seam = FeatureSeams.SECRET_DECODER,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [nameof(FirstDecoder), nameof(SecondDecoder)],
			Add = static (builder, key) => _ = IsFirst(key) ? builder.AddSecretDecoder<FirstDecoder>() : builder.AddSecretDecoder<SecondDecoder>(),
			AddOverload = static (builder, key) => _ = IsFirst(key) ? builder.AddSecretDecoder(new FirstDecoder()) : builder.AddSecretDecoder(new SecondDecoder()),
			Owns = static (services, key, _) => services.Any(descriptor => descriptor.ServiceType == typeof(ISecretDecoder) && !descriptor.IsKeyedService && string.Equals(ImplementationName(descriptor), key, StringComparison.Ordinal)),
		},
		"output-parser" => new FeatureVerbSet
		{
			// The verb selects the parser of a credential domain and records nothing in the feature log, so the cells of this pair run as expected red cells, with the message they fail with today.
			Seam = FeatureSeams.OUTPUT_PARSER,
			Scope = FeatureScope.Domain,
			Owner = CoreOwner,
			Keys = [nameof(FirstOutputParser), nameof(SecondOutputParser)],
			Use = static (builder, key) => _ = IsFirst(key) ? builder.UseOutputParser<FirstOutputParser>() : builder.UseOutputParser<SecondOutputParser>(),
		},
		"driver" => new FeatureVerbSet
		{
			Seam = FeatureSeams.DRIVER,
			Scope = FeatureScope.Container,
			Owner = DriverScopes.OWNER,
			Keys = ["acme_os", "beta_os"],
			Add = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.Add(DriverScopes.OWNER, DriverScopes.Definition(key))),
			Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.Remove(DriverScopes.OWNER, key)),
			Update = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.Update(DriverScopes.OWNER, key, static definition => definition)),
			Configure = static builder => _ = builder.ConfigureDrivers(static _ => { }),
		},
		"driver-group" => new FeatureVerbSet
		{
			// The verb removes every driver of a group and reports the group, so this pair supplies Remove only, with the groups as its keys.
			Seam = FeatureSeams.DRIVER,
			Scope = FeatureScope.Container,
			Keys = ["AcmeGroup", "BetaGroup"],
			Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.RemoveGroup(DriverScopes.OWNER, key)),
		},
		"alias" => new FeatureVerbSet
		{
			Seam = FeatureSeams.PLATFORM_DATA,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = ["alias.lab_first", "alias.lab_second"],
			Add = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.AddAlias(key["alias.".Length..], "generic")),
			Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.RemoveAlias(key["alias.".Length..])),
			Configure = static builder => _ = builder.ConfigureDrivers(static _ => { }),
		},
		"command-set" => new FeatureVerbSet
		{
			Seam = FeatureSeams.PLATFORM_DATA,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [.. _commandSets.Keys],
			Add = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.AddFileTransferCommandSet(_commandSets[key])),
			Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.RemoveFileTransferCommandSet(key["command-set.".Length..])),
			Configure = static builder => _ = builder.ConfigureDrivers(static _ => { }),
		},
		"extension" => new FeatureVerbSet
		{
			Seam = FeatureSeams.PLATFORM_DATA,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = ["extension.generic.acme.first", "extension.generic.acme.second"],
			Add = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.AddPlatformExtension("generic", new StubExtension(key["extension.generic.".Length..]))),
			Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.RemovePlatformExtension("generic", key["extension.generic.".Length..])),
			Update = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.UpdatePlatformExtension("generic", new StubExtension(key["extension.generic.".Length..]))),
			Configure = static builder => _ = builder.ConfigureDrivers(static _ => { }),
		},
		"signature" => new FeatureVerbSet
		{
			Seam = FeatureSeams.PLATFORM_DATA,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [DriverFeatureKeys.Signature("generic", _firstSignature), DriverFeatureKeys.Signature("generic", _secondSignature)],
			Add = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.AddDetectionSignature("generic", SignatureOf(key))),
			Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.RemoveDetectionSignature("generic", SignatureOf(key))),
			Configure = static builder => _ = builder.ConfigureDrivers(static _ => { }),
		},
		_ => throw new ArgumentOutOfRangeException(nameof(pair)),
	};

	private static bool IsFirst(string key) => key.Contains("First", StringComparison.Ordinal) || string.Equals(key, "alpha", StringComparison.Ordinal);

	private static DetectionSignature SignatureOf(string key) => string.Equals(key, DriverFeatureKeys.Signature("generic", _firstSignature), StringComparison.Ordinal) ? _firstSignature : _secondSignature;

	private static VolatileLineRule VolatileOf(string key) => string.Equals(key, ConfigBuilderExtensions.VolatileRuleKey(_firstVolatile), StringComparison.Ordinal) ? _firstVolatile : _secondVolatile;

	private static SecretLineRule SecretOf(string key) => string.Equals(key, ConfigBuilderExtensions.SecretRuleKey(_firstSecret), StringComparison.Ordinal) ? _firstSecret : _secondSecret;

	private static string? ImplementationName(ServiceDescriptor descriptor) => (descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType())?.Name;

	// The probe of what an item owns, for the items of the governance scope: a registration of the service whose implementation carries the name in the key (the key of such an item is its kind, a dot and the name of its type).
	private static bool Holds(IServiceCollection services, Type serviceType, string kind, string key) =>
		services.Any(descriptor => descriptor.ServiceType == serviceType
			&& !descriptor.IsKeyedService
			&& string.Equals(kind + "." + ImplementationName(descriptor), key, StringComparison.Ordinal));

	private static bool Implements(ServiceDescriptor descriptor, Type serviceType, string key, string? domain)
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

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstAuditSink : RecordingAuditSink;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondAuditSink : RecordingAuditSink;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstApprovalHook : RecordingApprovalHook;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondApprovalHook : RecordingApprovalHook;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstCommandPolicy : RecordingCommandPolicy;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondCommandPolicy : RecordingCommandPolicy;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstTranscriptSink : ProbeTranscriptSink;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondTranscriptSink : ProbeTranscriptSink;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstFilter : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken) => continuation(cancellationToken);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondFilter : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken) => continuation(cancellationToken);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstStateSource : IStateSource
	{
		public string Name => nameof(FirstStateSource);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondStateSource : IStateSource
	{
		public string Name => nameof(SecondStateSource);
	}

	private sealed class NamedInventorySource(string name) : IDeviceInventorySource
	{
		public string Name { get; } = name;

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.CompletedTask.ConfigureAwait(false);
			yield break;
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstFacilityProvider : IDeviceCapabilityProvider<FacilityOne>
	{
		public ValueTask<FacilityOne?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<FacilityOne?>(null);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondFacilityProvider : IDeviceCapabilityProvider<FacilityTwo>
	{
		public ValueTask<FacilityTwo?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<FacilityTwo?>(null);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstParser : IStructuredOutputParser
	{
		public string Name => nameof(FirstParser);

		public int Priority => 0;

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondParser : IStructuredOutputParser
	{
		public string Name => nameof(SecondParser);

		public int Priority => 0;

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstCredentialProvider : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) => ValueTask.FromResult<DeviceCredentials?>(null);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondCredentialProvider : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) => ValueTask.FromResult<DeviceCredentials?>(null);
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

	private sealed class IdleScan : IStatefulSecretLineScan
	{
		public void Observe(string line, int indent)
		{
		}

		public string Redact(string line, int indent) => line;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstOutputParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondOutputParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	private sealed class FirstDecoder : ISecretDecoder
	{
		public string Scheme => "first";

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);
	}

	private sealed class SecondDecoder : ISecretDecoder
	{
		public string Scheme => "second";

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);
	}
}
