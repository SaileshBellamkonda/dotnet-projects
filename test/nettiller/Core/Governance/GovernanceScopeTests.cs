// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the scope of the governance verbs: every <c>Add</c> verb belongs to the whole container, whatever builder it is called on, so it is recorded in the feature log with the container scope, and a call from the builder of
/// a credential domain is information that it applies to every domain, never a problem.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GovernanceScopeTests : IDisposable
{
	private const string EVERY_DOMAIN_TEXT = "The call belongs to the whole container, so it applies to every credential domain, not only to the one of this builder.";

	private readonly List<ServiceProvider> _providers = [];

	/// <summary>Gets one row for each governance verb, with the key that the verb records.</summary>
	/// <value>The name of the verb and the key.</value>
	public static TheoryData<string, string> Verbs =>
		new()
		{
			{ nameof(GovernanceBuilderExtensions.AddAuditSink) + "<T>", "audit-sink.GovernanceAuditSink" },
			{ nameof(GovernanceBuilderExtensions.AddAuditSink) + "(instance)", "audit-sink.GovernanceAuditSink" },
			{ nameof(GovernanceBuilderExtensions.AddApprovalHook) + "<T>", "approval-hook.GovernanceApprovalHook" },
			{ nameof(GovernanceBuilderExtensions.AddApprovalHook) + "(instance)", "approval-hook.GovernanceApprovalHook" },
			{ nameof(GovernanceBuilderExtensions.AddCommandPolicy) + "<T>", "command-policy.GovernanceCommandPolicy" },
			{ nameof(GovernanceBuilderExtensions.AddCommandPolicy) + "(instance)", "command-policy.GovernanceCommandPolicy" },
			{ nameof(GovernanceBuilderExtensions.AddCommandPolicy) + "(delegate)", "command-policy.delegate" },
		};

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider;
	}

	private static INetTillerBuilder Call(INetTillerBuilder builder, string verb) => verb switch
	{
		"AddAuditSink<T>" => builder.ConfigureGovernance(static governance => governance.AddAuditSink<GovernanceAuditSink>()),
		"AddAuditSink(instance)" => builder.ConfigureGovernance(static governance => governance.AddAuditSink(new GovernanceAuditSink())),
		"AddApprovalHook<T>" => builder.ConfigureGovernance(static governance => governance.AddApprovalHook<GovernanceApprovalHook>()),
		"AddApprovalHook(instance)" => builder.ConfigureGovernance(static governance => governance.AddApprovalHook(new GovernanceApprovalHook())),
		"AddCommandPolicy<T>" => builder.ConfigureGovernance(static governance => governance.AddCommandPolicy<GovernanceCommandPolicy>()),
		"AddCommandPolicy(instance)" => builder.ConfigureGovernance(static governance => governance.AddCommandPolicy(new GovernanceCommandPolicy())),
		"AddCommandPolicy(delegate)" => builder.ConfigureGovernance(static governance => governance.AddCommandPolicy(static options => options.DenyPatterns.Add("^reload"))),
		_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "No such verb."),
	};

	/// <summary>
	/// Verifies that every governance verb records an addition with the container scope, under the owner of the core, on the governance seam, and that the first call writes no finding.
	/// </summary>
	/// <param name="verb">The verb.</param>
	/// <param name="key">The key that the verb records.</param>
	[Theory]
	[MemberData(nameof(Verbs))]
	public void GovernanceVerb_OnTheDefaultBuilder_RecordsTheContainerScope(string verb, string key)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Call(builder, verb);
		ServiceProvider provider = Build(services);
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		FeatureRecord record = Assert.Single(catalog.History);
		Assert.Equal(new FeatureRecord(FeatureSeams.GOVERNANCE, key, FeatureAction.Added, FeatureScope.Container, null, FeatureOwners.CORE), record);
		Assert.Equal([record], catalog.Effective);
		Assert.Empty(catalog.Findings);
		Assert.True(catalog.Has(FeatureSeams.GOVERNANCE, key, "any-domain"));
	}

	/// <summary>
	/// Verifies that a governance verb called from the builder of a credential domain registers for the whole container, records the container scope, and is information that it applies to every domain, never a problem; the
	/// host still starts.
	/// </summary>
	/// <param name="verb">The verb.</param>
	/// <param name="key">The key that the verb records.</param>
	[Theory]
	[MemberData(nameof(Verbs))]
	public void GovernanceVerb_OnAKeyedBuilder_IsInformationThatItAppliesToEveryDomain(string verb, string key)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");

		// Act
		_ = Call(builder, verb);
		ServiceProvider provider = Build(services);
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, key, "lab", FeatureSeverity.Information, EVERY_DOMAIN_TEXT, FeatureOwners.CORE), finding);
		FeatureRecord record = Assert.Single(catalog.Effective);
		Assert.Equal(FeatureScope.Container, record.Scope);
		Assert.Equal(key, record.Key);
		Assert.True(catalog.Has(FeatureSeams.GOVERNANCE, key, null));
		_ = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab");
		_ = provider.GetRequiredKeyedService<INetTillerClient>("lab");
	}

	/// <summary>
	/// Verifies that calling a verb again for the same type registers nothing again and records nothing again.
	/// </summary>
	[Fact]
	public void Add_ForTheSameTypeTwice_RegistersAndRecordsOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddAuditSink<GovernanceAuditSink>().AddAuditSink<GovernanceAuditSink>().AddApprovalHook<GovernanceApprovalHook>().AddApprovalHook<GovernanceApprovalHook>());
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").ConfigureGovernance(static governance => governance.AddAuditSink<GovernanceAuditSink>());
		ServiceProvider provider = Build(services);
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		_ = Assert.Single(provider.GetServices<IAuditSink>());
		_ = Assert.Single(provider.GetServices<IApprovalHook>());
		Assert.Equal(["audit-sink.GovernanceAuditSink", "approval-hook.GovernanceApprovalHook"], catalog.History.Select(static record => record.Key));
	}

	/// <summary>
	/// Verifies that the delegate overload of the command policy stays non-idempotent: a delegate cannot be compared, so every call registers a policy, and the feature log holds the one item.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_WithADelegateTwice_RegistersTwoPolicies()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddCommandPolicy(static options => options.DenyPatterns.Add("^reload")).AddCommandPolicy(static options => options.DenyPatterns.Add("^erase")));
		ServiceProvider provider = Build(services);
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal(2, provider.GetServices<ICommandPolicy>().Count());
		FeatureRecord record = Assert.Single(catalog.Effective);
		Assert.Equal("command-policy.delegate", record.Key);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that one type that implements two governance interfaces is registered for both, and that the two additions are two items: the key says what the type was added as.
	/// </summary>
	[Fact]
	public void Add_ForOneTypeThatIsASinkAndAHook_RegistersBoth()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddAuditSink<SinkAndHook>().AddApprovalHook<SinkAndHook>());
		ServiceProvider provider = Build(services);
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		_ = Assert.IsType<SinkAndHook>(Assert.Single(provider.GetServices<IAuditSink>()));
		_ = Assert.IsType<SinkAndHook>(Assert.Single(provider.GetServices<IApprovalHook>()));
		Assert.Equal(["audit-sink.SinkAndHook", "approval-hook.SinkAndHook"], catalog.Effective.Select(static record => record.Key));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that the name of a type that is longer than a feature name allows does not make the verb throw: the key is cut to the longest length, and the item is registered.
	/// </summary>
	[Fact]
	public void Add_ForATypeWithAVeryLongName_CutsTheKeyAndRegistersTheItem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddAuditSink<AuditSinkWithAVeryLongNameThatGoesOnAndOnBeyondTheLimitOfSixtyFourCharactersOfAFeatureName>());
		ServiceProvider provider = Build(services);
		FeatureRecord record = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective);

		// Assert
		_ = Assert.Single(provider.GetServices<IAuditSink>());
		Assert.Equal(64, record.Key.Length);
		Assert.StartsWith("audit-sink.AuditSinkWithAVeryLongName", record.Key, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a sink that the application registered by hand, before the verb was called, is not registered again, and that the verb still records the addition.
	/// </summary>
	[Fact]
	public void AddAuditSink_ForASinkTheApplicationRegistered_RegistersNothingAndRecordsTheAddition()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<IAuditSink, GovernanceAuditSink>();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddAuditSink<GovernanceAuditSink>());
		ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(provider.GetServices<IAuditSink>());
		Assert.True(provider.GetRequiredService<FeatureCatalog>().Has(FeatureSeams.GOVERNANCE, "audit-sink.GovernanceAuditSink", null));
	}

	private sealed class GovernanceAuditSink : IAuditSink
	{
		public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class AuditSinkWithAVeryLongNameThatGoesOnAndOnBeyondTheLimitOfSixtyFourCharactersOfAFeatureName : IAuditSink
	{
		public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}

	private sealed class GovernanceApprovalHook : IApprovalHook
	{
		public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken) => ValueTask.FromResult(ApprovalDecision.Allow());
	}

	private sealed class GovernanceCommandPolicy : ICommandPolicy
	{
		public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands) => CommandPolicyDecision.Allow();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SinkAndHook : IAuditSink, IApprovalHook
	{
		public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken) => ValueTask.FromResult(ApprovalDecision.Allow());
	}
}
