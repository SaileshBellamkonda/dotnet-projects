// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests that the configuration inventory source is not a default group: it is absent after <c>AddNetTiller</c> and after <c>RemoveDefaults</c>, even when the configuration holds entries, and that it is in the registry and in
/// the catalog, under the name of the source, only once <c>AddConfigurationInventorySource</c> adds it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigurationInventoryOptInTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private sealed class SameNameSource : IDeviceInventorySource
	{
		public string Name => "configuration";

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.CompletedTask.ConfigureAwait(false);
			yield break;
		}
	}

	// The smallest builder a verb can be called on: a scope builder over a plain service collection, with no NetTiller registration at all.
	private sealed class BareStateBuilder(IServiceCollection services) : IStateBuilder
	{
		public IServiceCollection Services => services;

		public string? Name => null;
	}

	private static IConfiguration Config(params IEnumerable<(string Key, string? Value)> values) =>
		new ConfigurationBuilder().AddInMemoryCollection(values.Select(static pair => new KeyValuePair<string, string?>(pair.Key, pair.Value))).Build();

	private static IConfiguration FleetConfig() => Config(
		("NetTiller:Inventory:0:Name", "edge-1"),
		("NetTiller:Inventory:0:Host", "10.0.0.1"),
		("Fleet:Edge:0:Name", "custom-1"),
		("Fleet:Edge:0:Host", "10.9.9.1"));

	private static ServiceCollection Services(IConfiguration configuration)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton(configuration);
		return services;
	}

	private static async Task<string[]> NamesOfAsync(IDeviceInventorySource source)
	{
		List<string> names = [];
		await foreach (DeviceInventoryEntry entry in source.ListAsync(Ct))
		{
			names.Add(entry.Name);
		}

		return [.. names];
	}

	/// <summary>
	/// Verifies that no inventory source is registered, listed in the catalog or found in the registry after the defaults, with or without <c>RemoveDefaults</c>, although the configuration holds entries under the default section.
	/// </summary>
	/// <param name="removeDefaults">Whether <c>RemoveDefaults</c> is called.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddNetTiller_WithoutTheVerb_HasNoConfigurationInventorySource_EvenWithEntriesInTheConfiguration(bool removeDefaults)
	{
		// Arrange
		ServiceCollection services = Services(FleetConfig());
		INetTillerBuilder builder = services.AddNetTiller();
		if (removeDefaults)
		{
			_ = builder.RemoveDefaults();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InventorySourceRegistry registry = provider.GetRequiredService<InventorySourceRegistry>();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Empty(registry.All);
		Assert.Null(registry.Find("configuration"));
		Assert.Empty(provider.GetServices<IDeviceInventorySource>());
		Assert.DoesNotContain(catalog.History, static record => record.Seam == "inventory-source");
	}

	/// <summary>
	/// Verifies that the verb adds the source to the registry, that the source reads the devices of the configuration of the container, and that <c>RemoveDefaults</c> after the verb leaves it.
	/// </summary>
	[Fact]
	public async Task AddConfigurationInventorySource_AddsTheSourceToTheRegistry_AndItListsTheDevicesOfTheConfiguration()
	{
		// Arrange
		ServiceCollection services = Services(FleetConfig());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddConfigurationInventorySource()).RemoveDefaults();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InventorySourceRegistry registry = provider.GetRequiredService<InventorySourceRegistry>();
		IDeviceInventorySource? source = registry.Find("configuration");

		// Assert
		Assert.NotNull(source);
		Assert.IsType<ConfigurationDeviceInventorySource>(source);
		Assert.Equal("configuration", source.Name);
		Assert.Equal(["edge-1"], await NamesOfAsync(source));
		Assert.Same(source, Assert.Single(provider.GetServices<IDeviceInventorySource>()));
	}

	/// <summary>
	/// Verifies that the verb makes the registry of the inventory sources itself: on a scope builder over a plain service collection, with nothing registered but a configuration, the registry is there.
	/// </summary>
	[Fact]
	public void AddConfigurationInventorySource_OnABuilderOverAPlainServiceCollection_ProvidesTheRegistryOfTheSources()
	{
		// Arrange
		ServiceCollection services = Services(FleetConfig());
		_ = new BareStateBuilder(services).AddConfigurationInventorySource();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InventorySourceRegistry? registry = provider.GetService<InventorySourceRegistry>();

		// Assert
		Assert.NotNull(registry);
	}

	/// <summary>
	/// Verifies that the source is one instance for the whole container: two scopes of the container are given the same source.
	/// </summary>
	[Fact]
	public void AddConfigurationInventorySource_GivesEveryScopeTheSameSource()
	{
		// Arrange
		ServiceCollection services = Services(FleetConfig());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddConfigurationInventorySource());
		using ServiceProvider provider = services.BuildServiceProvider();
		using IServiceScope first = provider.CreateScope();
		using IServiceScope second = provider.CreateScope();

		// Act
		IDeviceInventorySource fromFirst = first.ServiceProvider.GetRequiredService<IDeviceInventorySource>();
		IDeviceInventorySource fromSecond = second.ServiceProvider.GetRequiredService<IDeviceInventorySource>();

		// Assert
		Assert.Same(fromFirst, fromSecond);
	}

	/// <summary>
	/// Pins what the removal verbs do to a source of the verb: removing a source that answers to the name of the verb records the removal in the feature log, but the registration the verb made stays, so the container still
	/// resolves the source. A host that wants to take the source away registers an instance itself.
	/// </summary>
	[Fact]
	public void RemoveInventorySource_OfAnInstanceNamedLikeTheSourceOfTheVerb_RecordsTheRemoval_ButTheRegistrationOfTheVerbStays()
	{
		// Arrange
		ServiceCollection services = Services(FleetConfig());
		ConfigurationDeviceInventorySource namedLikeIt = new(FleetConfig(), new DeviceInventoryConfigurationOptions());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(state => state.AddConfigurationInventorySource().RemoveInventorySource(namedLikeIt));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		IDeviceInventorySource? still = provider.GetRequiredService<InventorySourceRegistry>().Find("configuration");

		// Assert
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed], catalog.History.Where(static record => record.Seam == "inventory-source" && record.Key == "configuration").Select(static record => record.Action));
		_ = Assert.IsType<ConfigurationDeviceInventorySource>(still);
	}

	/// <summary>
	/// Verifies that the verb records itself in the feature log, once, as an addition to the inventory-source seam under the name of the source, for the whole container and under the owner of the core.
	/// </summary>
	[Fact]
	public void AddConfigurationInventorySource_RecordsTheFeatureUnderTheNameOfTheSource()
	{
		// Arrange
		ServiceCollection services = Services(FleetConfig());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddConfigurationInventorySource());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureRecord record = Assert.Single(catalog.Effective, static record => record.Seam == "inventory-source");

		// Assert
		Assert.Equal("configuration", record.Key);
		Assert.Equal(FeatureAction.Added, record.Action);
		Assert.Equal(FeatureScope.Container, record.Scope);
		Assert.Equal("GoldBull.NetTiller.Core", record.Owner);
		Assert.Null(record.Domain);
	}

	/// <summary>
	/// Verifies that the options choose the section and the name: the source reads that section only and the feature log knows it by that name.
	/// </summary>
	[Fact]
	public async Task AddConfigurationInventorySource_WithOptions_ReadsTheSectionOfTheOptions_UnderTheNameOfTheOptions()
	{
		// Arrange
		ServiceCollection services = Services(FleetConfig());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddConfigurationInventorySource(new DeviceInventoryConfigurationOptions { SectionPath = "Fleet:Edge", Name = "fleet.edge" }));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InventorySourceRegistry registry = provider.GetRequiredService<InventorySourceRegistry>();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Null(registry.Find("configuration"));
		Assert.Equal(["custom-1"], await NamesOfAsync(Assert.IsType<ConfigurationDeviceInventorySource>(registry.Find("fleet.edge"))));
		Assert.Equal("fleet.edge", Assert.Single(catalog.Effective, static record => record.Seam == "inventory-source").Key);
	}

	/// <summary>
	/// Verifies that two sources of different names, each with its own section, are both registered, in the order of the calls.
	/// </summary>
	[Fact]
	public async Task AddConfigurationInventorySource_CalledForTwoSections_RegistersBoth_InTheOrderOfTheCalls()
	{
		// Arrange
		ServiceCollection services = Services(FleetConfig());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state
			.AddConfigurationInventorySource(new DeviceInventoryConfigurationOptions { SectionPath = "Fleet:Edge", Name = "fleet.edge" })
			.AddConfigurationInventorySource());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IReadOnlyList<IDeviceInventorySource> sources = provider.GetRequiredService<InventorySourceRegistry>().All;

		// Assert
		Assert.Equal(["fleet.edge", "configuration"], sources.Select(static source => source.Name));
		Assert.Equal(["custom-1"], await NamesOfAsync(sources[0]));
		Assert.Equal(["edge-1"], await NamesOfAsync(sources[1]));
	}

	/// <summary>
	/// Verifies that calling the verb again with the same name registers the source once, and records it once.
	/// </summary>
	[Fact]
	public void AddConfigurationInventorySource_CalledTwiceWithTheSameName_RegistersTheSourceOnce()
	{
		// Arrange
		ServiceCollection services = Services(FleetConfig());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddConfigurationInventorySource().AddConfigurationInventorySource());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		_ = Assert.Single(provider.GetServices<IDeviceInventorySource>());
		_ = Assert.Single(catalog.History, static record => record.Seam == "inventory-source");
	}

	/// <summary>
	/// Verifies that invalid options are refused when the verb is called, before anything is registered or recorded, so a bad name or limit is not found when the first listing is asked for.
	/// </summary>
	[Fact]
	public void AddConfigurationInventorySource_WithInvalidOptions_Throws_AndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = Services(FleetConfig());
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act and Assert
		_ = Assert.Throws<ArgumentException>(() => builder.ConfigureState(static state => state.AddConfigurationInventorySource(new DeviceInventoryConfigurationOptions { Name = "two words" })));
		_ = Assert.Throws<ArgumentException>(() => builder.ConfigureState(static state => state.AddConfigurationInventorySource(new DeviceInventoryConfigurationOptions { SectionPath = " " })));
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => builder.ConfigureState(static state => state.AddConfigurationInventorySource(new DeviceInventoryConfigurationOptions { MaxEntries = 0 })));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Empty(provider.GetServices<IDeviceInventorySource>());
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().History, static record => record.Seam == "inventory-source");
	}

	/// <summary>
	/// Verifies that a missing builder and missing options are refused.
	/// </summary>
	[Fact]
	public void AddConfigurationInventorySource_WithNullArguments_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerStateBuilderExtensions.AddConfigurationInventorySource(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerStateBuilderExtensions.AddConfigurationInventorySource(null!, new DeviceInventoryConfigurationOptions()));
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();
		_ = Assert.Throws<ArgumentNullException>(() => builder.ConfigureState(static state => state.AddConfigurationInventorySource(null!)));
	}

	/// <summary>
	/// Verifies that a container without a configuration fails when the sources are created, and does not fail before: the source needs the configuration of the host, like the binding of the options of NetTiller.
	/// </summary>
	[Fact]
	public void AddConfigurationInventorySource_WithoutAConfigurationInTheContainer_FailsWhenTheSourceIsCreated()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddConfigurationInventorySource());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		_ = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<InventorySourceRegistry>());
	}

	/// <summary>
	/// Verifies that the verb takes part in the check of the names that the host runs on start: a source of another type that answers to the same name is a failure of the start, with the fixed text of the check.
	/// </summary>
	[Fact]
	public void AddConfigurationInventorySource_WithAnotherSourceOfTheSameName_FailsTheValidationOnStart()
	{
		// Arrange
		ServiceCollection services = Services(FleetConfig());
		_ = services.AddSingleton<IDeviceInventorySource>(new SameNameSource());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddConfigurationInventorySource());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<FeatureValidationOptions>>().Value);

		// Assert
		Assert.Contains("Two different sources answer to this name, so only the first one registered would be used. Give each source a name of its own.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the check of the names passes for the source of the verb when no other source answers to its name.
	/// </summary>
	[Fact]
	public void AddConfigurationInventorySource_WithNoOtherSourceOfTheName_PassesTheValidationOnStart()
	{
		// Arrange
		ServiceCollection services = Services(FleetConfig());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddConfigurationInventorySource());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureValidationOptions options = provider.GetRequiredService<IOptions<FeatureValidationOptions>>().Value;

		// Assert
		Assert.NotNull(options);
	}
}
