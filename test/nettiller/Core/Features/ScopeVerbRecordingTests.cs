// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests that the verbs which register the items of the governance, configuration-rule, state, observability and capability areas, and the flat verbs of the structured parsers, record themselves in the feature log: the seam,
/// the key, the scope and the owner, and the clash with another owner.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScopeVerbRecordingTests
{
	private const string CORE = "GoldBull.NetTiller.Core";

	private const string OTHER_OWNER = "Contoso.NetTiller.Other";

	private static FeatureCatalog Catalog(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	private static FeatureRecord Single(FeatureCatalog catalog, string seam) => Assert.Single(catalog.Effective, record => string.Equals(record.Seam, seam, StringComparison.OrdinalIgnoreCase));

	/// <summary>
	/// Verifies that an operation filter is recorded on the governance seam for the whole container, with the kind in the key.
	/// </summary>
	[Fact]
	public void AddOperationFilter_RecordsTheFilterForTheWholeContainer()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>());
		FeatureRecord record = Single(Catalog(services), FeatureSeams.GOVERNANCE);

		// Assert
		Assert.Equal("operation-filter.FirstFilter", record.Key);
		Assert.Equal(FeatureScope.Container, record.Scope);
		Assert.Equal(CORE, record.Owner);
		Assert.Equal(FeatureAction.Added, record.Action);
	}

	/// <summary>
	/// Verifies that a transcript sink is recorded for the credential domain of the builder, the default builder included.
	/// </summary>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddTranscriptSink_RecordsTheSinkInTheDomainOfTheBuilder(string? domain)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: domain).ConfigureObservability(static observability => observability.AddTranscriptSink<ProbeTranscriptSink>());
		FeatureRecord record = Single(Catalog(services), FeatureSeams.TRANSCRIPT_SINK);

		// Assert
		Assert.Equal("transcript-sink.ProbeTranscriptSink", record.Key);
		Assert.Equal(FeatureScope.Domain, record.Scope);
		Assert.Equal(domain, record.Domain);
		Assert.Equal(CORE, record.Owner);
	}

	/// <summary>
	/// Verifies that a volatile-line rule and a secret-line rule are recorded for the whole container, under keys that hold no pattern.
	/// </summary>
	[Fact]
	public void AddConfigRules_RecordTheRulesForTheWholeContainer()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureConfigRules(static rules => rules
			.AddVolatileLineRule(new VolatileLineRule(@"^! stamp \d+$", "acme_os", "AcmeOS prints a counter."))
			.AddSecretLineRule(new SecretLineRule(@"^\s*seed\s+(?<secret>\S+)\s*$", "AcmeOS prints its seed.")));
		List<FeatureRecord> records = [.. Catalog(services).Effective.Where(static record => record.Seam == FeatureSeams.CONFIG_RULE)];

		// Assert
		Assert.Equal(2, records.Count);
		Assert.All(records, static record => Assert.Equal(FeatureScope.Container, record.Scope));
		Assert.All(records, static record => Assert.Equal(CORE, record.Owner));
		Assert.All(records, static record => Assert.DoesNotContain("stamp", record.Key, StringComparison.Ordinal));
		Assert.All(records, static record => Assert.DoesNotContain("seed", record.Key, StringComparison.Ordinal));
		Assert.StartsWith("volatile-line.", records[0].Key, StringComparison.Ordinal);
		Assert.StartsWith("secret-line.", records[1].Key, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a state source is recorded for the whole container, under the name of its type.
	/// </summary>
	[Fact]
	public void AddStateSource_RecordsTheSourceForTheWholeContainer()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureState(static state => state.AddStateSource<CliSource>());
		FeatureRecord record = Single(Catalog(services), FeatureSeams.STATE_SOURCE);

		// Assert
		Assert.Equal("CliSource", record.Key);
		Assert.Equal(FeatureScope.Container, record.Scope);
		Assert.Equal(CORE, record.Owner);
	}

	/// <summary>
	/// Verifies that an inventory source that is added as an instance is recorded under its name, so that a source of the same name from another owner is a clash and a problem.
	/// </summary>
	[Fact]
	public void AddInventorySource_OfANameAnotherOwnerAdded_IsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = builder.RecordFeature(FeatureSeams.INVENTORY_SOURCE, "cmdb", FeatureAction.Added, FeatureScope.Container, OTHER_OWNER);

		// Act
		_ = builder.ConfigureState(static state => state.AddInventorySource(new NamedInventory("cmdb")));
		FeatureCatalog catalog = Catalog(services);

		// Assert
		FeatureFinding finding = Assert.Single(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Equal(FeatureSeams.INVENTORY_SOURCE, finding.Seam);
		Assert.Equal("cmdb", finding.Key);
		Assert.Equal(OTHER_OWNER, Single(catalog, FeatureSeams.INVENTORY_SOURCE).Owner);
	}

	/// <summary>
	/// Verifies that a capability provider is recorded on its own seam for the whole container.
	/// </summary>
	[Fact]
	public void AddCapabilityProvider_RecordsTheProviderForTheWholeContainer()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureCapabilities(static capabilities => capabilities.AddCapabilityProvider<PlainFacility, PlainFacilityProvider>());
		FeatureRecord record = Single(Catalog(services), "capability-provider");

		// Assert
		Assert.Equal("PlainFacility.PlainFacilityProvider", record.Key);
		Assert.Equal(FeatureScope.Container, record.Scope);
		Assert.Equal(CORE, record.Owner);
	}

	/// <summary>
	/// Verifies that a structured output parser is recorded for the credential domain of the builder.
	/// </summary>
	[Fact]
	public void AddStructuredOutputParser_RecordsTheParserInTheDomainOfTheBuilder()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").AddStructuredOutputParser<LabParser>();
		FeatureRecord record = Single(Catalog(services), FeatureSeams.STRUCTURED_PARSER);

		// Assert
		Assert.Equal("LabParser", record.Key);
		Assert.Equal(FeatureScope.Domain, record.Scope);
		Assert.Equal("lab", record.Domain);
		Assert.Equal(CORE, record.Owner);
	}

	/// <summary>
	/// Verifies that an order for the state sources of a device type is a problem while the container holds no state source: the call would do nothing.
	/// </summary>
	[Fact]
	public void UpdateStateSourceOrder_WithoutAnyStateSource_IsAProblem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureState(static state => state.UpdateStateSourceOrder("cisco_ios", "cli"));
		FeatureCatalog catalog = Catalog(services);

		// Assert
		FeatureFinding finding = Assert.Single(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Equal(FeatureSeams.STATE_SOURCE, finding.Seam);
		Assert.Equal("cli", finding.Key);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstFilter : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken) => continuation(cancellationToken);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class CliSource : IStateSource
	{
		public string Name => "cli";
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
	private sealed class PlainFacilityProvider : IDeviceCapabilityProvider<PlainFacility>
	{
		public ValueTask<PlainFacility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<PlainFacility?>(null);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class LabParser : IStructuredOutputParser
	{
		public string Name => "lab";

		public int Priority => 0;

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
