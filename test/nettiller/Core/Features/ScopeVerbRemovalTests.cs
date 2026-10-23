// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Connections;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of what the <c>Remove</c> and <c>Update</c> verbs of the governance, configuration-rule, state, observability and structured-parser areas do to the service collection and to the feature log: the registration goes, the other
/// items keep their order, the log says what happened, and the verbs apply in the order of the calls.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScopeVerbRemovalTests
{
	private const string OTHER_OWNER = "Contoso.NetTiller.Other";

	private static FeatureCatalog Catalog(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	#region Governance

	/// <summary>
	/// Verifies that removing a governance item by type, or by an instance of the type, takes its registration out and leaves the other items in their order, whichever way the item was added.
	/// </summary>
	[Fact]
	public void RemoveGovernanceItems_TakeTheRegistrationOut_AndKeepTheOthersInOrder()
	{
		// Arrange
		ServiceCollection services = new();
		SecondSink second = new();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(governance => governance
			.AddAuditSink<FirstSink>()
			.AddAuditSink(second)
			.AddAuditSink<ThirdSink>()
			.AddApprovalHook<FirstHook>()
			.AddApprovalHook(new SecondHook())
			.AddCommandPolicy<FirstPolicy>()
			.AddCommandPolicy(new SecondPolicy())
			.AddOperationFilter<FirstOperationFilter>()
			.AddOperationFilter<SecondOperationFilter>());

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance
			.RemoveAuditSink<FirstSink>()
			.RemoveAuditSink(new ThirdSink())
			.RemoveApprovalHook<SecondHook>()
			.RemoveApprovalHook(new FirstHook())
			.RemoveCommandPolicy<SecondPolicy>()
			.RemoveCommandPolicy(new FirstPolicy())
			.RemoveOperationFilter<FirstOperationFilter>());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(second, Assert.Single(provider.GetServices<IAuditSink>()));
		Assert.Empty(provider.GetServices<IApprovalHook>());
		Assert.Empty(provider.GetServices<ICommandPolicy>());
		Assert.IsType<SecondOperationFilter>(Assert.Single(provider.GetServices<INetTillerOperationFilter>()));
	}

	/// <summary>
	/// Verifies that a removal is recorded as removed for the whole container under the owner of Core, and that the item can be added again afterwards, in the position of the call.
	/// </summary>
	[Fact]
	public void RemoveAuditSink_ThenAddAgain_RegistersItAtTheEnd()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddAuditSink<FirstSink>().AddAuditSink<SecondSink>());

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.RemoveAuditSink<FirstSink>().AddAuditSink<FirstSink>());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal([typeof(SecondSink), typeof(FirstSink)], [.. provider.GetServices<IAuditSink>().Select(static sink => sink.GetType())]);
		Assert.Contains(catalog.History, static record => record.Action == FeatureAction.Removed && record.Key == "audit-sink.FirstSink" && record.Scope == FeatureScope.Container && record.Owner == "GoldBull.NetTiller.Core");
		Assert.Contains(catalog.Effective, static record => record.Key == "audit-sink.FirstSink");
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that a filter that the host registered directly is removed by type as well, because the registration is found by its type and not by the log.
	/// </summary>
	[Fact]
	public void RemoveOperationFilter_OfAFilterRegisteredDirectly_RemovesIt()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<INetTillerOperationFilter, FirstOperationFilter>();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.RemoveOperationFilter<FirstOperationFilter>());
		FeatureCatalog catalog = Catalog(services);

		// Assert
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(INetTillerOperationFilter));
		Assert.Contains(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Information && finding.Key == "operation-filter.FirstOperationFilter");
	}

	/// <summary>
	/// Verifies that the callback form of a command policy is not idempotent: each call adds a policy, the log holds one item for all of them, and no verb removes them.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_WithACallbackTwice_AddsTwoPoliciesAndOneRecord()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance
			.AddCommandPolicy(static options => options.DenyPatterns.Add("^reload"))
			.AddCommandPolicy(static options => options.DenyPatterns.Add("^reload")));
		FeatureCatalog catalog = Catalog(services);

		// Assert
		Assert.Equal(2, services.Count(static descriptor => descriptor.ServiceType == typeof(ICommandPolicy)));
		Assert.Single(catalog.History, static record => record.Key == "command-policy.delegate");
	}

	/// <summary>
	/// Verifies that a governance item another package added under the same key is a problem, and that the call registers nothing.
	/// </summary>
	[Fact]
	public void AddAuditSink_OfAKeyAnotherOwnerAdded_IsAProblemAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = builder.RecordFeature(FeatureSeams.GOVERNANCE, "audit-sink.FirstSink", FeatureAction.Added, FeatureScope.Container, OTHER_OWNER);

		// Act
		_ = builder.ConfigureGovernance(static governance => governance.AddAuditSink<FirstSink>());
		FeatureCatalog catalog = Catalog(services);

		// Assert
		Assert.Single(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem && finding.Key == "audit-sink.FirstSink");
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IAuditSink));
	}

	#endregion

	#region Configuration rules

	/// <summary>
	/// Verifies that a removed volatile-line rule no longer drops its line from the hash, that one rule can be removed without the other, and that the built-in patterns stay.
	/// </summary>
	[Fact]
	public void RemoveVolatileLineRule_StopsTheRuleFromDroppingItsLine()
	{
		// Arrange
		VolatileLineRule first = new(@"^! first \d+$", "acme_os", "AcmeOS prints a first counter.");
		VolatileLineRule second = new(@"^! second \d+$", "acme_os", "AcmeOS prints a second counter.");
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureConfigRules(rules => rules.AddVolatileLineRule(first).AddVolatileLineRule(second));

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureConfigRules(rules => rules.RemoveVolatileLineRule(first with { Evidence = "Another text." }));
		using ServiceProvider provider = services.BuildServiceProvider();
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Assert
		Assert.False(normalizer.IsVolatileLine("! first 12", "acme_os"));
		Assert.True(normalizer.IsVolatileLine("! second 12", "acme_os"));
	}

	/// <summary>
	/// Verifies that a removed secret-line rule leaves the registry, and that a rule that was never added is information.
	/// </summary>
	[Fact]
	public void RemoveSecretLineRule_TakesTheRuleOutOfTheRegistry()
	{
		// Arrange
		SecretLineRule rule = new(@"^\s*seed\s+(?<secret>\S+)\s*$", "AcmeOS prints its seed.");
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureConfigRules(rules => rules.AddSecretLineRule(rule));

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureConfigRules(rules => rules.RemoveSecretLineRule(rule).RemoveSecretLineRule(rule));
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Empty(provider.GetRequiredService<ConfigRuleRegistry>().SecretRules);
		Assert.Single(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Information && finding.Key.StartsWith("secret-line.", StringComparison.Ordinal));
		Assert.DoesNotContain(catalog.Effective, static record => record.Seam == FeatureSeams.CONFIG_RULE);
	}

	/// <summary>
	/// Verifies that the keys of the rules hold no part of a pattern or of a device type, and that they differ for rules that differ.
	/// </summary>
	[Fact]
	public void RuleKeys_HoldNoPatternAndDifferByRule()
	{
		// Arrange
		VolatileLineRule rule = new(@"^! stamp \d+$", "acme_os", "Evidence.");

		// Act
		string key = ConfigBuilderExtensions.VolatileRuleKey(rule);

		// Assert
		Assert.True(FeatureNames.IsValidName(key));
		Assert.DoesNotContain("stamp", key, StringComparison.Ordinal);
		Assert.DoesNotContain("acme", key, StringComparison.Ordinal);
		Assert.NotEqual(key, ConfigBuilderExtensions.VolatileRuleKey(rule with { DeviceType = "other_os" }));
		Assert.NotEqual(key, ConfigBuilderExtensions.VolatileRuleKey(rule with { Pattern = @"^! stamp2 \d+$" }));
		Assert.Equal(key, ConfigBuilderExtensions.VolatileRuleKey(rule with { Evidence = "Other." }));
	}

	#endregion

	#region State

	/// <summary>
	/// Verifies that a removed state source leaves the registry and that the order lists that name it by its name keep the name, which no source answers to any more.
	/// </summary>
	[Fact]
	public void RemoveStateSource_TakesTheSourceOutOfTheRegistry()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<NetconfSource>().UpdateStateSourceOrder("junos", "netconf", "cli"));

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureState(static state => state.RemoveStateSource<NetconfSource>());
		using ServiceProvider provider = services.BuildServiceProvider();
		StateSourceRegistry registry = provider.GetRequiredService<StateSourceRegistry>();

		// Assert
		Assert.Equal(["cli"], [.. registry.All.Select(static source => source.Name)]);
		Assert.Equal(["cli"], [.. registry.For("junos").Select(static source => source.Name)]);
	}

	/// <summary>
	/// Verifies that an order is set in the position of the call: the list is used for its device type, and the last list for a device type wins.
	/// </summary>
	[Fact]
	public void UpdateStateSourceOrder_SetsTheOrderOfTheDeviceType_AndTheLastListWins()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureState(static state => state
			.AddStateSource<CliSource>()
			.AddStateSource<NetconfSource>()
			.UpdateStateSourceOrder("junos", "cli", "netconf")
			.UpdateStateSourceOrder("junos", "netconf"));
		using ServiceProvider provider = services.BuildServiceProvider();
		StateSourceRegistry registry = provider.GetRequiredService<StateSourceRegistry>();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal(["netconf"], [.. registry.For("junos").Select(static source => source.Name)]);
		Assert.Equal(["cli", "netconf"], [.. registry.For("cisco_ios").Select(static source => source.Name)]);
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Contains(catalog.History, static record => record.Action == FeatureAction.Updated && record.Key == "netconf" && record.Seam == FeatureSeams.STATE_SOURCE);
	}

	/// <summary>
	/// Verifies that an order that is set before any state source exists is a problem for each name, because the verbs apply in the order of the calls.
	/// </summary>
	[Fact]
	public void UpdateStateSourceOrder_BeforeTheSourcesAreAdded_IsAProblemForEachName()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureState(static state => state.UpdateStateSourceOrder("junos", "cli", "netconf").AddStateSource<CliSource>());
		FeatureCatalog catalog = Catalog(services);

		// Assert
		Assert.Equal(["cli", "netconf"], [.. catalog.Findings.Where(static finding => finding.Severity == FeatureSeverity.Problem).Select(static finding => finding.Key).Order(StringComparer.Ordinal)]);
	}

	/// <summary>
	/// Verifies that an inventory source is removed by type or as an instance, each way only the registrations it names, and that two instances of one type are told apart by their names.
	/// </summary>
	[Fact]
	public void RemoveInventorySource_ByTypeAndByInstance_RemovesOnlyTheNamedRegistration()
	{
		// Arrange
		NamedInventory kept = new("kept");
		NamedInventory dropped = new("dropped");
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureState(state => state.AddInventorySource<TypedInventory>().AddInventorySource(kept).AddInventorySource(dropped));

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureState(state => state.RemoveInventorySource(dropped));
		using ServiceProvider afterInstance = services.BuildServiceProvider();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureState(static state => state.RemoveInventorySource<TypedInventory>());
		using ServiceProvider afterType = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["typed", "kept"], [.. afterInstance.GetRequiredService<InventorySourceRegistry>().All.Select(static source => source.Name)]);
		Assert.Equal(["kept"], [.. afterType.GetRequiredService<InventorySourceRegistry>().All.Select(static source => source.Name)]);
	}

	#endregion

	#region Observability

	/// <summary>
	/// Verifies that a transcript sink is removed for the service key of the builder only: the default builder removes the sink of the default registration, and a keyed builder the sink of its own domain.
	/// </summary>
	[Fact]
	public void RemoveTranscriptSink_RemovesTheSinkOfTheKeyOfTheBuilderOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureObservability(static observability => observability.AddTranscriptSink<FirstTranscriptSink>());
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").ConfigureObservability(static observability => observability.AddTranscriptSink<FirstTranscriptSink>().AddTranscriptSink(new SecondTranscriptSink()));

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").ConfigureObservability(static observability => observability.RemoveTranscriptSink<FirstTranscriptSink>().RemoveTranscriptSink(new SecondTranscriptSink()));
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.IsType<FirstTranscriptSink>(Assert.Single(provider.GetServices<ISessionTranscriptSink>()));
		Assert.Empty(provider.GetKeyedServices<ISessionTranscriptSink>("lab"));
		Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.TRANSCRIPT_SINK);
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	#endregion

	#region Structured parsers

	/// <summary>
	/// Verifies that a structured parser is removed for the service key of the builder only, and that the parsers that are left keep their order.
	/// </summary>
	[Fact]
	public void RemoveStructuredOutputParser_RemovesTheParserOfTheKeyOfTheBuilderOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().AddStructuredOutputParser<FirstParser>().AddStructuredOutputParser<SecondParser>();
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").AddStructuredOutputParser<FirstParser>();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().RemoveStructuredOutputParser<FirstParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.IsType<SecondParser>(Assert.Single(provider.GetServices<IStructuredOutputParser>()));
		Assert.IsType<FirstParser>(Assert.Single(provider.GetKeyedServices<IStructuredOutputParser>("lab")));
	}

	/// <summary>
	/// Verifies that the bounds of the chain are changed from the bounds in force, that the calls apply in order, that the result replaces the registration, and that the call is an update of the whole container and never a problem.
	/// </summary>
	[Fact]
	public void UpdateStructuredParseLimits_ChangesTheBoundsInForce_InTheOrderOfTheCalls()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton(new StructuredParseLimits { MaxInputLength = 4, Timeout = TimeSpan.FromSeconds(3) });

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab")
			.UpdateStructuredParseLimits(static limits => limits with { MaxInputLength = 100 })
			.UpdateStructuredParseLimits(static limits => limits with { Timeout = Timeout.InfiniteTimeSpan });
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		StructuredParseLimits limits = provider.GetRequiredService<StructuredParseLimits>();
		Assert.Equal(100, limits.MaxInputLength);
		Assert.Equal(Timeout.InfiniteTimeSpan, limits.Timeout);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(StructuredParseLimits));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Contains(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Information && finding.Domain == "lab" && finding.Key == "parse-limits");
		Assert.Equal(2, catalog.History.Count(static record => record.Action == FeatureAction.Updated && record.Key == "parse-limits" && record.Scope == FeatureScope.Container));
	}

	/// <summary>
	/// Verifies that the update starts from the defaults when no bounds were registered, and that a missing update is refused.
	/// </summary>
	[Fact]
	public void UpdateStructuredParseLimits_WithoutRegisteredBounds_StartsFromTheDefaults()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = builder.UpdateStructuredParseLimits(static limits => limits with { MaxInputLength = 7 });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		StructuredParseLimits limits = provider.GetRequiredService<StructuredParseLimits>();
		Assert.Equal(7, limits.MaxInputLength);
		Assert.Equal(StructuredParseLimits.DefaultTimeout, limits.Timeout);
		_ = Assert.Throws<ArgumentNullException>(() => builder.UpdateStructuredParseLimits(null!));
	}

	#endregion

	#region Secret decoders

	/// <summary>
	/// Verifies that a decoder that was added by type loses its scheme when the scheme is removed, although the scheme is known only once the container has created the decoder.
	/// </summary>
	[Fact]
	public async Task RemoveSecretDecoder_OfADecoderAddedByType_StopsItAnsweringTheScheme()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<VaultDecoder>().AddSecretDecoder<EnvDecoder>();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().RemoveSecretDecoder("vault");
		using ServiceProvider provider = services.BuildServiceProvider();
		SecretDecoders decoders = SecretDecoders.Of(provider, null);

		// Assert
		Assert.Equal("from-env-fake-1", await decoders.ResolveAsync("secret:env:X", SecretMember.Password, TestContext.Current.CancellationToken));
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await decoders.ResolveAsync("secret:vault:X", SecretMember.Password, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies that removing a scheme that none of the decoders added by type answers is information, written once the container has created the decoders and the scheme can be told, and that a removal that
	/// matched a decoder writes none.
	/// </summary>
	[Fact]
	public void RemoveSecretDecoder_OfASchemeNoDecoderAddedByTypeAnswers_IsInformationOnceTheDecodersAreComposed()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<VaultDecoder>().RemoveSecretDecoder("nowhere").RemoveSecretDecoder("vault");
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		int before = catalog.Findings.Count;

		// Act
		_ = SecretDecoders.Of(provider, null);
		_ = SecretDecoders.Of(provider, null);

		// Assert
		Assert.Equal(0, before);
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.SECRET_DECODER, "nowhere", null, FeatureSeverity.Information, FeatureOperations.NOTHING_TO_REMOVE, FeatureOwners.CORE), finding);
	}

	/// <summary>
	/// Verifies that a removal applies to the decoders that were registered before it: a decoder for the scheme that is added afterwards answers.
	/// </summary>
	[Fact]
	public async Task RemoveSecretDecoder_ThenAddADecoderForTheScheme_TheNewDecoderAnswers()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<VaultDecoder>().RemoveSecretDecoder("vault").AddSecretDecoder(RecordingSecretDecoder.Fixed("vault", "from-new-fake-1"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		SecretDecoders decoders = SecretDecoders.Of(provider, null);

		// Assert
		Assert.Equal("from-new-fake-1", await decoders.ResolveAsync("secret:vault:X", SecretMember.Password, TestContext.Current.CancellationToken));
		Assert.Empty(decoders.Problems);
	}

	/// <summary>
	/// Verifies that the default builder removes the shared decoders and a keyed builder those of its own domain, so that after a keyed removal the shared decoder serves that domain again.
	/// </summary>
	[Fact]
	public async Task RemoveSecretDecoder_FromAKeyedBuilder_RemovesTheDecoderOfThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<VaultDecoder>();
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").AddSecretDecoder<OtherVaultDecoder>();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").RemoveSecretDecoder("vault");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal("from-vault-fake-1", await SecretDecoders.Of(provider, "lab").ResolveAsync("secret:vault:X", SecretMember.Password, TestContext.Current.CancellationToken));
		Assert.Equal("from-vault-fake-1", await SecretDecoders.Of(provider, null).ResolveAsync("secret:vault:X", SecretMember.Password, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies that an instance that was added with a known scheme leaves the catalog with its removal, and that the removal is recorded under the scheme.
	/// </summary>
	[Fact]
	public void RemoveSecretDecoder_OfAnInstance_RemovesItsEntryFromTheCatalog()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder(new VaultDecoder());

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().RemoveSecretDecoder("vault");
		FeatureCatalog catalog = Catalog(services);

		// Assert
		Assert.DoesNotContain(catalog.Effective, static record => record.Seam == FeatureSeams.SECRET_DECODER);
		Assert.Contains(catalog.History, static record => record.Action == FeatureAction.Removed && record.Key == "vault");
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that a scheme that breaks the grammar, or is missing, is refused with a message that does not repeat it.
	/// </summary>
	[Fact]
	public void RemoveSecretDecoder_WithABadScheme_IsRefused()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords();

		// Act
		ArgumentException bad = Assert.Throws<ArgumentException>(() => builder.RemoveSecretDecoder("Bad Scheme"));

		// Assert
		Assert.DoesNotContain("Bad Scheme", bad.Message, StringComparison.Ordinal);
		_ = Assert.Throws<ArgumentNullException>(() => builder.RemoveSecretDecoder(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => SecretDecoderBuilderExtensions.RemoveSecretDecoder(null!, "vault"));
	}

	#endregion

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstSink : RecordingAuditSink;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondSink : RecordingAuditSink;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class ThirdSink : RecordingAuditSink;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstHook : RecordingApprovalHook;

	private sealed class SecondHook : RecordingApprovalHook;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstPolicy : RecordingCommandPolicy;

	private sealed class SecondPolicy : RecordingCommandPolicy;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstTranscriptSink : ProbeTranscriptSink;

	private sealed class SecondTranscriptSink : ProbeTranscriptSink;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstOperationFilter : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken) => continuation(cancellationToken);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondOperationFilter : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken) => continuation(cancellationToken);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class CliSource : IStateSource
	{
		public string Name => "cli";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class NetconfSource : IStateSource
	{
		public string Name => "netconf";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class TypedInventory : IDeviceInventorySource
	{
		public string Name => "typed";

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.CompletedTask.ConfigureAwait(false);
			yield break;
		}
	}

	private sealed class NamedInventory(string name) : IDeviceInventorySource
	{
		public string Name { get; } = name;

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.CompletedTask.ConfigureAwait(false);
			yield break;
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstParser : IStructuredOutputParser
	{
		public string Name => "first";

		public int Priority => 0;

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondParser : IStructuredOutputParser
	{
		public string Name => "second";

		public int Priority => 0;

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	private sealed class VaultDecoder : ISecretDecoder
	{
		public string Scheme => "vault";

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>("from-vault-fake-1");
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class OtherVaultDecoder : ISecretDecoder
	{
		public string Scheme => "vault";

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>("from-other-vault-fake-1");
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class EnvDecoder : ISecretDecoder
	{
		public string Scheme => "env";

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>("from-env-fake-1");
	}
}
