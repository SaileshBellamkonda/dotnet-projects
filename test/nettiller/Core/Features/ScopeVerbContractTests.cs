// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The feature-verb contract, run against every pair of verbs of the governance, configuration-rule, state, observability and capability scopes, and against the flat verbs of the structured parsers and the secret decoders.
/// </summary>
/// <remarks>
/// <para>
/// Each pair has a harness of its own, so a failure names the pair. The seams of the whole container (governance, configuration rules, state and inventory sources, capability providers) run the scenarios of <c>Add</c>,
/// <c>Remove</c> and <c>Update</c> and the one about a container verb on a keyed builder, for the verbs a pair supplies. The seams of the credential domain (transcript sinks, structured parsers) run the
/// scenarios of <c>Add</c> and <c>Remove</c>: a verb of a domain called from the builder of that domain is not a call that applies to every domain. The secret decoders can be removed by scheme only, whereas the log
/// names an added decoder by its type, so that pair supplies <c>Remove</c> with the schemes as its keys.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScopeVerbContractTests
{
	private const string ADD_TWICE = "Add_TheSameItemTwice_ChangesNothingTheSecondTime";

	private const string REMOVE_ABSENT = "Remove_OfAnAbsentItem_RecordsInformationNotAProblem";

	private const string UPDATE_ABSENT = "Update_OfAnAbsentItem_RecordsAProblem";

	private const string KEYED = "ContainerVerb_FromAKeyedBuilder_RecordsInformation";

	/// <summary>Gets the pairs of verbs and the scenarios that apply to each, as theory data.</summary>
	public static TheoryData<string, string> Cases { get; } = Build();

	/// <summary>
	/// Verifies that the verbs of a pair keep the contract of the scenario.
	/// </summary>
	/// <param name="pair">The pair of verbs, for example <c>audit-sink</c> or <c>state-source</c>.</param>
	/// <param name="scenario">The name of the scenario of the contract.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Theory]
	[MemberData(nameof(Cases))]
	public Task Scenario_OnAPairOfVerbs_Passes(string pair, string scenario) =>
		FeatureVerbContractScenarios.Find(scenario).RunAsync(new PairHarness(pair), TestContext.Current.CancellationToken);

	private static TheoryData<string, string> Build()
	{
		TheoryData<string, string> cases = new();
		foreach (string pair in (string[])["audit-sink", "approval-hook", "command-policy", "operation-filter", "volatile-line", "secret-line", "capability-provider"])
		{
			cases.Add(pair, ADD_TWICE);
			cases.Add(pair, KEYED);
		}

		foreach (string pair in (string[])["audit-sink", "approval-hook", "command-policy", "operation-filter", "volatile-line", "secret-line", "state-source", "inventory-source", "transcript-sink", "structured-parser", "secret-decoder"])
		{
			cases.Add(pair, REMOVE_ABSENT);
		}

		foreach (string pair in (string[])["state-source", "inventory-source", "transcript-sink", "structured-parser"])
		{
			cases.Add(pair, ADD_TWICE);
		}

		foreach (string pair in (string[])["state-source", "inventory-source"])
		{
			cases.Add(pair, KEYED);
		}

		cases.Add("state-source", UPDATE_ABSENT);
		return cases;
	}

	private sealed class PairHarness(string pair) : IFeatureVerbContractHarness
	{
		private static readonly VolatileLineRule _firstVolatile = new(@"^! first \d+$", "acme_os", "AcmeOS prints a first counter.");

		private static readonly VolatileLineRule _secondVolatile = new(@"^! second \d+$", "acme_os", "AcmeOS prints a second counter.");

		private static readonly SecretLineRule _firstSecret = new(@"^\s*first\s+(?<secret>\S+)\s*$", "AcmeOS prints a first secret.");

		private static readonly SecretLineRule _secondSecret = new(@"^\s*second\s+(?<secret>\S+)\s*$", "AcmeOS prints a second secret.");

		private static readonly FrozenDictionary<string, NamedInventorySource> _inventories = new Dictionary<string, NamedInventorySource>(StringComparer.Ordinal)
		{
			["alpha"] = new NamedInventorySource("alpha"),
			["beta"] = new NamedInventorySource("beta"),
		}.ToFrozenDictionary(StringComparer.Ordinal);

		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } = [Set(pair)];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}

		private static bool IsFirst(string key) => key.Contains("First", StringComparison.Ordinal);

		private static FeatureVerbSet Set(string pair) => pair switch
		{
			"audit-sink" => new FeatureVerbSet
			{
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Keys = ["audit-sink.FirstAuditSink", "audit-sink.SecondAuditSink"],
				Add = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.AddAuditSink<FirstAuditSink>() : governance.AddAuditSink<SecondAuditSink>()),
				Remove = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.RemoveAuditSink<FirstAuditSink>() : governance.RemoveAuditSink<SecondAuditSink>()),
			},
			"approval-hook" => new FeatureVerbSet
			{
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Keys = ["approval-hook.FirstApprovalHook", "approval-hook.SecondApprovalHook"],
				Add = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.AddApprovalHook<FirstApprovalHook>() : governance.AddApprovalHook<SecondApprovalHook>()),
				Remove = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.RemoveApprovalHook<FirstApprovalHook>() : governance.RemoveApprovalHook<SecondApprovalHook>()),
			},
			"command-policy" => new FeatureVerbSet
			{
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Keys = ["command-policy.FirstCommandPolicy", "command-policy.SecondCommandPolicy"],
				Add = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.AddCommandPolicy<FirstCommandPolicy>() : governance.AddCommandPolicy<SecondCommandPolicy>()),
				Remove = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.RemoveCommandPolicy<FirstCommandPolicy>() : governance.RemoveCommandPolicy<SecondCommandPolicy>()),
			},
			"operation-filter" => new FeatureVerbSet
			{
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Keys = ["operation-filter.FirstFilter", "operation-filter.SecondFilter"],
				Add = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.AddOperationFilter<FirstFilter>() : governance.AddOperationFilter<SecondFilter>()),
				Remove = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = IsFirst(key) ? governance.RemoveOperationFilter<FirstFilter>() : governance.RemoveOperationFilter<SecondFilter>()),
			},
			"volatile-line" => new FeatureVerbSet
			{
				Seam = FeatureSeams.CONFIG_RULE,
				Scope = FeatureScope.Container,
				Keys = [ConfigBuilderExtensions.VolatileRuleKey(_firstVolatile), ConfigBuilderExtensions.VolatileRuleKey(_secondVolatile)],
				Add = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.AddVolatileLineRule(VolatileOf(key))),
				Remove = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.RemoveVolatileLineRule(VolatileOf(key))),
			},
			"secret-line" => new FeatureVerbSet
			{
				Seam = FeatureSeams.CONFIG_RULE,
				Scope = FeatureScope.Container,
				Keys = [ConfigBuilderExtensions.SecretRuleKey(_firstSecret), ConfigBuilderExtensions.SecretRuleKey(_secondSecret)],
				Add = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(SecretOf(key))),
				Remove = static (builder, key) => _ = builder.ConfigureConfigRules(rules => rules.RemoveSecretLineRule(SecretOf(key))),
			},
			"state-source" => new FeatureVerbSet
			{
				Seam = FeatureSeams.STATE_SOURCE,
				Scope = FeatureScope.Container,
				Keys = [nameof(FirstStateSource), nameof(SecondStateSource)],
				Add = static (builder, key) => _ = builder.ConfigureState(state => _ = IsFirst(key) ? state.AddStateSource<FirstStateSource>() : state.AddStateSource<SecondStateSource>()),
				Remove = static (builder, key) => _ = builder.ConfigureState(state => _ = IsFirst(key) ? state.RemoveStateSource<FirstStateSource>() : state.RemoveStateSource<SecondStateSource>()),
				Update = static (builder, key) => _ = builder.ConfigureState(state => state.UpdateStateSourceOrder("cisco_ios", key)),
			},
			"inventory-source" => new FeatureVerbSet
			{
				Seam = FeatureSeams.INVENTORY_SOURCE,
				Scope = FeatureScope.Container,
				Keys = ["alpha", "beta"],
				Add = static (builder, key) => _ = builder.ConfigureState(state => state.AddInventorySource(_inventories[key])),
				Remove = static (builder, key) => _ = builder.ConfigureState(state => state.RemoveInventorySource(_inventories[key])),
			},
			"transcript-sink" => new FeatureVerbSet
			{
				Seam = FeatureSeams.TRANSCRIPT_SINK,
				Scope = FeatureScope.Domain,
				Keys = ["transcript-sink.FirstTranscriptSink", "transcript-sink.SecondTranscriptSink"],
				Add = static (builder, key) => _ = builder.ConfigureObservability(observability => _ = IsFirst(key) ? observability.AddTranscriptSink<FirstTranscriptSink>() : observability.AddTranscriptSink<SecondTranscriptSink>()),
				Remove = static (builder, key) => _ = builder.ConfigureObservability(observability => _ = IsFirst(key) ? observability.RemoveTranscriptSink<FirstTranscriptSink>() : observability.RemoveTranscriptSink<SecondTranscriptSink>()),
			},
			"capability-provider" => new FeatureVerbSet
			{
				Seam = FeatureSeams.CAPABILITY_PROVIDER,
				Scope = FeatureScope.Container,
				Keys = ["FacilityOne.FirstFacilityProvider", "FacilityTwo.SecondFacilityProvider"],
				Add = static (builder, key) => _ = builder.ConfigureCapabilities(capabilities => _ = IsFirst(key) ? capabilities.AddCapabilityProvider<FacilityOne, FirstFacilityProvider>() : capabilities.AddCapabilityProvider<FacilityTwo, SecondFacilityProvider>()),
			},
			"structured-parser" => new FeatureVerbSet
			{
				Seam = FeatureSeams.STRUCTURED_PARSER,
				Scope = FeatureScope.Domain,
				Keys = [nameof(FirstParser), nameof(SecondParser)],
				Add = static (builder, key) => _ = IsFirst(key) ? builder.AddStructuredOutputParser<FirstParser>() : builder.AddStructuredOutputParser<SecondParser>(),
				Remove = static (builder, key) => _ = IsFirst(key) ? builder.RemoveStructuredOutputParser<FirstParser>() : builder.RemoveStructuredOutputParser<SecondParser>(),
			},
			"secret-decoder" => new FeatureVerbSet
			{
				// The log names a decoder that was added by its type, and the scheme of such a decoder is not known when it is added, so the keys of this pair are the schemes that the verb removes.
				Seam = FeatureSeams.SECRET_DECODER,
				Scope = FeatureScope.Container,
				Keys = ["alpha", "beta"],
				Remove = static (builder, key) => _ = builder.RemoveSecretDecoder(key),
			},
			_ => throw new ArgumentOutOfRangeException(nameof(pair)),
		};

		private static VolatileLineRule VolatileOf(string key) => string.Equals(key, ConfigBuilderExtensions.VolatileRuleKey(_firstVolatile), StringComparison.Ordinal) ? _firstVolatile : _secondVolatile;

		private static SecretLineRule SecretOf(string key) => string.Equals(key, ConfigBuilderExtensions.SecretRuleKey(_firstSecret), StringComparison.Ordinal) ? _firstSecret : _secondSecret;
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
}
