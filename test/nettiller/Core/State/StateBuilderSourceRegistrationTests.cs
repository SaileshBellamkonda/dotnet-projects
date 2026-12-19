// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

using GoldBull.NetTiller.Core.Features;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests of the registration verbs of the state scope at the edges of what the service collection can hold: an inventory source instance whose name cannot be used as a key, a state source that the host put into the
/// collection without a verb, a state source of a derived type, and a state source registered under a key.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StateBuilderSourceRegistrationTests
{
	private static FeatureCatalog Catalog(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	private static string[] NamesOf(IReadOnlyList<IStateSource> sources) => [.. sources.Select(static source => source.Name)];

	private static FeatureRecord[] InventoryRecords(FeatureCatalog catalog) => [.. catalog.History.Where(static record => string.Equals(record.Seam, FeatureSeams.INVENTORY_SOURCE, StringComparison.OrdinalIgnoreCase))];

	private sealed class UnusableNameInventory : IDeviceInventorySource
	{
		public string Name => "not a usable name";

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.CompletedTask.ConfigureAwait(false);
			yield break;
		}
	}

	private class CliSource : IStateSource
	{
		public virtual string Name => "cli";
	}

	private sealed class DerivedCliSource : CliSource
	{
		public override string Name => "cli-derived";
	}

	private sealed class NetconfSource : IStateSource
	{
		public string Name => "netconf";
	}

	#region Inventory source instance with an unusable name

	/// <summary>
	/// Verifies that an inventory source instance whose name cannot be a key is still registered: the feature log knows it by the name of its type, the instance is the registration, and the registry then refuses the name with
	/// fixed text instead of the call failing.
	/// </summary>
	[Fact]
	public void AddInventorySource_WithAnInstanceOfAnUnusableName_RecordsItUnderItsType_AndTheRegistryRefusesTheName()
	{
		// Arrange
		ServiceCollection services = new();
		UnusableNameInventory source = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(state => state.AddInventorySource(source));
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(provider.GetRequiredService<InventorySourceRegistry>);

		// Assert
		FeatureRecord record = Assert.Single(InventoryRecords(catalog));
		Assert.Equal(nameof(UnusableNameInventory), record.Key);
		Assert.Equal(FeatureAction.Added, record.Action);
		Assert.Equal(FeatureScope.Container, record.Scope);
		Assert.Same(source, Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceInventorySource)).ImplementationInstance);
		Assert.Equal("A registered inventory source has a name that is not valid. A name has 1 to 64 letters, digits, dots, hyphens or underscores.", failure.Message);
	}

	/// <summary>
	/// Verifies that adding the same instance of an unusable name again changes nothing, because the record under the name of its type already puts it in force.
	/// </summary>
	[Fact]
	public void AddInventorySource_WithTheSameInstanceOfAnUnusableNameAgain_RegistersItOnce()
	{
		// Arrange
		ServiceCollection services = new();
		UnusableNameInventory source = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(state => state.AddInventorySource(source).AddInventorySource(source));
		FeatureCatalog catalog = Catalog(services);

		// Assert
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceInventorySource));
		Assert.Equal(nameof(UnusableNameInventory), Assert.Single(InventoryRecords(catalog)).Key);
	}

	/// <summary>
	/// Verifies that an instance of an unusable name is removed as any other instance: the registration goes and the log records the removal under the name of its type.
	/// </summary>
	[Fact]
	public void RemoveInventorySource_WithAnInstanceOfAnUnusableName_RemovesIt_AndRecordsTheRemovalUnderItsType()
	{
		// Arrange
		ServiceCollection services = new();
		UnusableNameInventory source = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(state => state.AddInventorySource(source));

		// Act
		_ = services.AddNetTiller().ConfigureState(state => state.RemoveInventorySource(source));
		FeatureCatalog catalog = Catalog(services);

		// Assert
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IDeviceInventorySource));
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed], [.. InventoryRecords(catalog).Select(static record => record.Action)]);
		Assert.All(InventoryRecords(catalog), static record => Assert.Equal(nameof(UnusableNameInventory), record.Key));
		Assert.DoesNotContain(catalog.Effective, static record => string.Equals(record.Seam, FeatureSeams.INVENTORY_SOURCE, StringComparison.OrdinalIgnoreCase));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that removing an instance of an unusable name that was never added is information under the name of its type, not an error, and changes nothing.
	/// </summary>
	[Fact]
	public void RemoveInventorySource_WithAnInstanceOfAnUnusableNameThatWasNeverAdded_IsInformation()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.RemoveInventorySource(new UnusableNameInventory()));
		FeatureCatalog catalog = Catalog(services);

		// Assert
		FeatureFinding finding = Assert.Single(catalog.Findings, static finding => string.Equals(finding.Seam, FeatureSeams.INVENTORY_SOURCE, StringComparison.OrdinalIgnoreCase));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(nameof(UnusableNameInventory), finding.Key);
		Assert.Equal(FeatureOperations.NOTHING_TO_REMOVE, finding.Text);
		Assert.Empty(InventoryRecords(catalog));
	}

	#endregion

	#region State sources the host registered itself

	/// <summary>
	/// Verifies that removing a state source by type also removes an instance of that type that the host put into the collection without a verb, and leaves the other sources in place.
	/// </summary>
	[Fact]
	public void RemoveStateSource_WithAnInstanceTheHostRegistered_RemovesItAndKeepsTheOthers()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IStateSource>(new CliSource());
		_ = services.AddSingleton<IStateSource>(new NetconfSource());

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.RemoveStateSource<CliSource>());
		using ServiceProvider provider = services.BuildServiceProvider();
		StateSourceRegistry registry = provider.GetRequiredService<StateSourceRegistry>();

		// Assert
		Assert.Equal(["netconf"], NamesOf(registry.All));
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that a registration holds a type only when it is exactly that type: an instance of a derived type stays when the base type is removed, and the derived type is removed on its own.
	/// </summary>
	[Fact]
	public void RemoveStateSource_ByAType_RemovesInstancesOfExactlyThatType()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IStateSource>(new CliSource());
		_ = services.AddSingleton<IStateSource>(new DerivedCliSource());
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.RemoveStateSource<CliSource>());
		using ServiceProvider afterBase = services.BuildServiceProvider();

		// Act
		_ = services.AddNetTiller().ConfigureState(static state => state.RemoveStateSource<DerivedCliSource>());
		using ServiceProvider afterDerived = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["cli-derived"], NamesOf(afterBase.GetRequiredService<StateSourceRegistry>().All));
		Assert.Empty(afterDerived.GetRequiredService<StateSourceRegistry>().All);
	}

	/// <summary>
	/// Verifies that an order list over a state source that the host registered without a verb is an update of the state-source seam, not a problem, because the container holds a state source.
	/// </summary>
	[Fact]
	public void UpdateStateSourceOrder_WithAStateSourceTheHostRegistered_IsAnUpdate_NotAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IStateSource>(new CliSource());

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.UpdateStateSourceOrder("junos", "cli"));
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		FeatureRecord record = Assert.Single(catalog.History, static record => string.Equals(record.Seam, FeatureSeams.STATE_SOURCE, StringComparison.OrdinalIgnoreCase));
		Assert.Equal(FeatureAction.Updated, record.Action);
		Assert.Equal("cli", record.Key);
		Assert.Equal(["cli"], NamesOf(provider.GetRequiredService<StateSourceRegistry>().For("junos")));
	}

	/// <summary>
	/// Verifies that a state source that the host registered under a key is not a state source of the container: an order list over it is a problem for each name, as when no source exists.
	/// </summary>
	[Fact]
	public void UpdateStateSourceOrder_WithOnlyAKeyedStateSource_IsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddKeyedSingleton<IStateSource, CliSource>("tenant");

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.UpdateStateSourceOrder("junos", "cli"));
		FeatureCatalog catalog = Catalog(services);

		// Assert
		FeatureFinding finding = Assert.Single(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Equal(FeatureSeams.STATE_SOURCE, finding.Seam);
		Assert.Equal("cli", finding.Key);
		Assert.Equal(FeatureOperations.NOTHING_TO_UPDATE, finding.Text);
		Assert.DoesNotContain(catalog.History, static record => string.Equals(record.Seam, FeatureSeams.STATE_SOURCE, StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// Verifies that a keyed registration of the contract does not hide an unkeyed state source that follows it: the order list is an update.
	/// </summary>
	[Fact]
	public void UpdateStateSourceOrder_WithAKeyedAndAnUnkeyedStateSource_CountsTheUnkeyedOne()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddKeyedSingleton<IStateSource, NetconfSource>("tenant");
		_ = services.AddSingleton<IStateSource>(new CliSource());

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.UpdateStateSourceOrder("junos", "cli"));
		FeatureCatalog catalog = Catalog(services);

		// Assert
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Contains(catalog.History, static record => record.Action == FeatureAction.Updated && record.Key == "cli" && string.Equals(record.Seam, FeatureSeams.STATE_SOURCE, StringComparison.OrdinalIgnoreCase));
	}

	#endregion
}
