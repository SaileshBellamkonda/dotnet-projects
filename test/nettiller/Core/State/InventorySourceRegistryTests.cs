// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests of the registration of inventory sources and of <see cref="InventorySourceRegistry"/>: sources are registered once whichever credential domain adds them, are kept in registration order, and are read by a host
/// through the registry; the registry is public with an internal constructor.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InventorySourceRegistryTests : IDisposable
{
	private readonly TempDirectory _temp = new();

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class AmsSource : IDeviceInventorySource
	{
		public string Name => "ams";

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.Yield();
			cancellationToken.ThrowIfCancellationRequested();
			yield return new DeviceInventoryEntry { Name = "ams-1", Host = "10.0.0.1" };
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class ParSource : IDeviceInventorySource
	{
		public string Name => "par";

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.Yield();
			cancellationToken.ThrowIfCancellationRequested();
			yield return new DeviceInventoryEntry { Name = "par-1", Host = "10.0.1.1" };
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class SecondAmsSource : IDeviceInventorySource
	{
		public string Name => "AMS";

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.Yield();
			cancellationToken.ThrowIfCancellationRequested();
			yield return new DeviceInventoryEntry { Name = "ams-2", Host = "10.0.0.2" };
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class BadNameSource : IDeviceInventorySource
	{
		public string Name => "not valid";

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.Yield();
			cancellationToken.ThrowIfCancellationRequested();
			yield break;
		}
	}

	// The verbs of the first package: one source.
	private static INetTillerBuilder AddFirst(INetTillerBuilder builder) => builder.ConfigureState(static state => state.AddInventorySource<ParSource>());

	// The verbs of the second package: two sources that share a name ignoring case.
	private static INetTillerBuilder AddSecond(INetTillerBuilder builder) => builder.ConfigureState(static state => state.AddInventorySource<AmsSource>().AddInventorySource<SecondAmsSource>());

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose() => _temp.Dispose();

	private static string[] NamesOf(IReadOnlyList<IDeviceInventorySource> sources) => [.. sources.Select(static source => source.Name)];

	private static InventorySourceRegistry RegistryOf(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<InventorySourceRegistry>();
	}

	#region Registration

	/// <summary>
	/// Verifies that registering the same source type again, from the same or from another credential domain, registers it once, and that the registry lists the source.
	/// </summary>
	[Fact]
	public void AddInventorySource_Again_RegistersItOnce_ForEveryCredentialDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddInventorySource<AmsSource>().AddInventorySource<AmsSource>());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureState(static state => state.AddInventorySource<AmsSource>());

		// Act
		IReadOnlyList<IDeviceInventorySource> sources = RegistryOf(services).All;

		// Assert
		_ = Assert.Single(sources);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceInventorySource));
	}

	/// <summary>
	/// Verifies that the sources are created by the container as singletons and that the registry is one singleton for every credential domain.
	/// </summary>
	[Fact]
	public void Registry_IsOneSingleton_ForEveryCredentialDomain_AndHoldsTheSingletonSources()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddInventorySource<AmsSource>());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureState(static state => state.AddInventorySource<ParSource>());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InventorySourceRegistry first = provider.GetRequiredService<InventorySourceRegistry>();
		InventorySourceRegistry second = provider.GetRequiredService<InventorySourceRegistry>();

		// Assert
		Assert.Same(first, second);
		Assert.Equal(["ams", "par"], NamesOf(first.All));
		Assert.True(provider.GetServices<IDeviceInventorySource>().SequenceEqual(first.All));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(InventorySourceRegistry));
	}

	/// <summary>
	/// Verifies that the registration returns the builder, so calls chain, and refuses a missing builder or source.
	/// </summary>
	[Fact]
	public void AddInventorySource_ReturnsTheBuilder_AndRefusesMissingArguments()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act
		INetTillerBuilder byType = builder.ConfigureState(static state => state.AddInventorySource<AmsSource>());
		INetTillerBuilder byInstance = builder.ConfigureState(static state => state.AddInventorySource(new ParSource()));

		// Assert
		Assert.Same(builder, byType);
		Assert.Same(builder, byInstance);
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerStateBuilderExtensions.AddInventorySource<AmsSource>(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerStateBuilderExtensions.AddInventorySource(null!, new AmsSource()));
		_ = Assert.Throws<ArgumentNullException>(() => builder.ConfigureState(static state => state.AddInventorySource(null!)));
	}

	/// <summary>
	/// Verifies that the same instance registered again changes nothing, and that two instances of one type (two files) are both registered, in order.
	/// </summary>
	[Fact]
	public void AddInventorySource_WithInstances_RegistersAnInstanceOnce_AndTwoInstancesOfOneTypeBoth()
	{
		// Arrange
		ServiceCollection services = new();
		FileDeviceInventorySource ams = new(new DeviceInventoryFileOptions { Root = _temp.Path, Path = "ams.json", Name = "ams-file" });
		FileDeviceInventorySource par = new(new DeviceInventoryFileOptions { Root = _temp.Path, Path = "par.csv", Name = "par-file" });
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(state => state.AddInventorySource(ams).AddInventorySource(par).AddInventorySource(ams));
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureState(state => state.AddInventorySource(par));

		// Act
		InventorySourceRegistry registry = RegistryOf(services);

		// Assert
		Assert.Equal(["ams-file", "par-file"], NamesOf(registry.All));
		Assert.Same(ams, registry.All[0]);
		Assert.Same(par, registry.All[1]);
	}

	/// <summary>
	/// Verifies that a service of the same contract that the host registered under a key does not get in the way of the registration by instance: the keyed descriptor is skipped when the registrations are looked at for
	/// the instance, it is not a source of the registry (the registry lists the unkeyed ones), and the same instance is still registered once.
	/// </summary>
	[Fact]
	public void AddInventorySource_WithInstance_AfterAKeyedRegistrationOfTheContract_RegistersItOnce_AndListsOnlyUnkeyedSources()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddKeyedSingleton<IDeviceInventorySource, AmsSource>("tenant");
		ParSource par = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(state => state.AddInventorySource(par).AddInventorySource(par));
		InventorySourceRegistry registry = RegistryOf(services);

		// Assert
		Assert.Equal(["par"], NamesOf(registry.All));
		Assert.Same(par, registry.All[0]);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceInventorySource) && !descriptor.IsKeyedService);
	}

	/// <summary>
	/// Verifies that a source is read from the registry end to end: the registry lists two file sources and each lists the entries of its own file.
	/// </summary>
	[Fact]
	public async Task Registry_ListsTheEntriesOfEachFileSource()
	{
		// Arrange
		_ = _temp.WriteFile("ams.json", Encoding.UTF8.GetBytes("""[{"name":"ams-1","host":"10.0.0.1","port":22}]"""));
		_ = _temp.WriteFile("par.csv", Encoding.UTF8.GetBytes("name,host\r\npar-1,10.0.1.1\r\n"));
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers()
			.ConfigureState(state => state.AddInventorySource(new FileDeviceInventorySource(new DeviceInventoryFileOptions { Root = _temp.Path, Path = "ams.json", Name = "ams-file" }))
			.AddInventorySource(new FileDeviceInventorySource(new DeviceInventoryFileOptions { Root = _temp.Path, Path = "par.csv", Name = "par-file" })));
		InventorySourceRegistry registry = RegistryOf(services);
		List<DeviceTarget> targets = [];

		// Act
		foreach (IDeviceInventorySource source in registry.All)
		{
			await foreach (DeviceInventoryEntry entry in source.ListAsync(Ct))
			{
				targets.Add(entry.ToTarget());
			}
		}

		// Assert
		Assert.Equal([new DeviceTarget("10.0.0.1", 22, null, "ams-1"), new DeviceTarget("10.0.1.1", null, null, "par-1")], targets);
	}

	#endregion

	#region Order

	/// <summary>
	/// Verifies that the sources are kept in registration order, whichever package added them, and that when two share a name, ignoring case, the one registered first is the source of that name.
	/// </summary>
	[Fact]
	public void All_AcrossTwoPackages_IsInRegistrationOrder_AndTheFirstSourceOfANameWins()
	{
		// Arrange
		ServiceCollection services = new();
		_ = AddSecond(AddFirst(services.AddNetTillerWithDefaultDrivers()));

		// Act
		IReadOnlyList<IDeviceInventorySource> sources = RegistryOf(services).All;

		// Assert
		Assert.Equal(["par", "ams"], NamesOf(sources));
		_ = Assert.IsType<AmsSource>(sources[1]);
	}

	/// <summary>
	/// Verifies that the packages in the other order give the other order.
	/// </summary>
	[Fact]
	public void All_WithThePackagesInTheOtherOrder_IsInThatOrder()
	{
		// Arrange
		ServiceCollection services = new();
		_ = AddFirst(AddSecond(services.AddNetTillerWithDefaultDrivers()));

		// Act
		IReadOnlyList<IDeviceInventorySource> sources = RegistryOf(services).All;

		// Assert
		Assert.Equal(["ams", "par"], NamesOf(sources));
	}

	#endregion

	#region Find

	/// <summary>
	/// Verifies that a source is found by its name ignoring case, and that an unknown name finds none.
	/// </summary>
	[Fact]
	public void Find_ByNameIgnoringCase_ReturnsTheSource_AndAnUnknownNameNone()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddInventorySource<AmsSource>().AddInventorySource<ParSource>());
		InventorySourceRegistry registry = RegistryOf(services);

		// Act
		IDeviceInventorySource? found = registry.Find("PAR");
		IDeviceInventorySource? none = registry.Find("lon");

		// Assert
		_ = Assert.IsType<ParSource>(found);
		Assert.Null(none);
		_ = Assert.Throws<ArgumentNullException>(() => registry.Find(null!));
	}

	#endregion

	#region Names and surface

	/// <summary>
	/// Verifies that a source whose name cannot be used fails the registry with fixed text instead of being skipped in silence.
	/// </summary>
	[Fact]
	public void Registry_WithASourceOfAnInvalidName_FailsWithFixedText()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddInventorySource<BadNameSource>());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(provider.GetRequiredService<InventorySourceRegistry>);

		// Assert
		Assert.Equal("A registered inventory source has a name that is not valid. A name has 1 to 64 letters, digits, dots, hyphens or underscores.", failure.Message);
	}

	/// <summary>
	/// Verifies that the registry refuses a missing list of sources.
	/// </summary>
	[Fact]
	public void Registry_WithoutSources_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => new InventorySourceRegistry(null!));
	}

	/// <summary>
	/// Verifies that the registry is a public sealed class of the state namespace, exported from the assembly, with an internal constructor and the two documented members, and that the inventory types are in that namespace.
	/// </summary>
	[Fact]
	public void Registry_IsAPublicSealedClass_WithAnInternalConstructor_AndTheTypesAreInTheStateNamespace()
	{
		// Arrange
		Type type = typeof(InventorySourceRegistry);
		Type[] inventoryTypes = [type, typeof(IDeviceInventorySource), typeof(DeviceInventoryEntry), typeof(FileDeviceInventorySource), typeof(DeviceInventoryFileOptions)];

		// Act
		Type[] exported = typeof(NetTillerClient).Assembly.GetExportedTypes();
		string[] members = [.. type.GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly).Where(static member => member is not ConstructorInfo).Select(static member => member.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.True(type.IsSealed);
		Assert.Empty(type.GetConstructors(BindingFlags.Instance | BindingFlags.Public));
		Assert.Equal(["All", "Find", "get_All"], members);
		Assert.All(inventoryTypes, inventoryType =>
		{
			Assert.True(inventoryType.IsPublic);
			Assert.Contains(inventoryType, exported);
			Assert.Equal("GoldBull.NetTiller.Core.State", inventoryType.Namespace);
		});
	}

	#endregion
}
