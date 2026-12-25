// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Tests of the verbs that register and remove lifecycle sources (<see cref="LifecycleSourceBuilderExtensions"/>): what ends up in the container, and what the feature log records.
/// </summary>
/// <remarks>
/// The expectations are those of the inventory source verbs of <c>NetTiller.Core</c>: a type once, instances each, removal by the route that added, and the owner of the package in the feature log. They differ in two places.
/// A type is also added after an instance of it, which <c>TryAddEnumerable</c> would count as already registered. And every distinct type and instance is registered even when two share a name, because nothing looks a
/// lifecycle source up by its name.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LifecycleRegistrationTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Inventory";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets the names of the feature-verb scenarios that fit keyed items of the whole container with an <c>Add</c> and a <c>Remove</c> verb.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> VerbScenarios =>
	[
		"Add_TheSameItemTwice_ChangesNothingTheSecondTime",
		"Remove_OfAnAbsentItem_RecordsInformationNotAProblem",
		"ContainerVerb_FromAKeyedBuilder_RecordsInformation",
		"Add_TwoItems_AreInForceInTheOrderTheyWereAdded",
		"Remove_OfAnItemInForce_DropsItsRegistrationsAndKeepsTheOthers",
		"Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding",
	];

	private static ServiceCollection Register(Action<IStateBuilder> configure, ServiceCollection? services = null, string? domain = null)
	{
		services ??= new ServiceCollection();
		_ = services.AddNetTiller(serviceKey: domain).ConfigureState(configure);
		return services;
	}

	private static List<IDeviceLifecycleSource> Sources(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return [.. provider.GetServices<IDeviceLifecycleSource>()];
	}

	/// <summary>
	/// Verifies that the owner that the verbs record is the name of the assembly of the package.
	/// </summary>
	[Fact]
	public void Owner_IsTheNameOfTheAssembly() => Assert.Equal(PACKAGE, typeof(IDeviceLifecycleSource).Assembly.GetName().Name);

	/// <summary>
	/// Verifies that a type that is added twice, from two credential domains, is registered once.
	/// </summary>
	[Fact]
	public void AddLifecycleSource_OfOneTypeTwice_RegistersItOnce()
	{
		// Arrange
		ServiceCollection services = Register(static state => state.AddLifecycleSource<FirstLifecycleSource>().AddLifecycleSource<FirstLifecycleSource>());

		// Act
		_ = Register(static state => state.AddLifecycleSource<FirstLifecycleSource>(), services, "edge");

		// Assert
		_ = Assert.IsType<FirstLifecycleSource>(Assert.Single(Sources(services)));
	}

	/// <summary>
	/// Verifies that two instances of one type are both registered, in the order they were added, and that the same instance is registered once.
	/// </summary>
	[Fact]
	public void AddLifecycleSource_OfTwoInstances_RegistersBothInOrder()
	{
		// Arrange
		FirstLifecycleSource one = new("one");
		FirstLifecycleSource two = new("two");

		// Act
		ServiceCollection services = Register(state => state.AddLifecycleSource(one).AddLifecycleSource(two).AddLifecycleSource(one));

		// Assert
		Assert.Equal([one, two], Sources(services));
	}

	/// <summary>
	/// Verifies that two sources that happen to share a name are both registered. Nothing looks a lifecycle source up by its name, so leaving one out would only lose its dates.
	/// </summary>
	[Fact]
	public void AddLifecycleSource_OfTwoInstancesWithOneName_RegistersBoth()
	{
		// Arrange
		FirstLifecycleSource one = new("file");
		FirstLifecycleSource two = new("file");

		// Act
		ServiceCollection services = Register(state => state.AddLifecycleSource(one).AddLifecycleSource(two));

		// Assert
		Assert.Equal([one, two], Sources(services));
	}

	/// <summary>
	/// Verifies that two types with one simple name, as two vendor packages may well declare, are both registered.
	/// </summary>
	[Fact]
	public void AddLifecycleSource_OfTwoTypesWithOneSimpleName_RegistersBoth()
	{
		// Act
		ServiceCollection services = Register(static state => state.AddLifecycleSource<VendorOne.FeedSource>().AddLifecycleSource<VendorTwo.FeedSource>());

		// Assert
		Assert.Equal(["vendor-one", "vendor-two"], Sources(services).Select(static source => source.Name));
	}

	/// <summary>
	/// Verifies that a type is added when only an instance of it was added before.
	/// </summary>
	[Fact]
	public void AddLifecycleSource_OfATypeAfterAnInstanceOfIt_RegistersBoth()
	{
		// Arrange
		FirstLifecycleSource instance = new("second-server");

		// Act
		ServiceCollection services = Register(state => state.AddLifecycleSource(instance).AddLifecycleSource<FirstLifecycleSource>());

		// Assert
		List<IDeviceLifecycleSource> sources = Sources(services);
		Assert.Equal(2, sources.Count);
		Assert.Same(instance, sources[0]);
		Assert.Equal("first", sources[1].Name);
	}

	/// <summary>
	/// Verifies that removing a type takes its registration by type away and leaves instances and other types.
	/// </summary>
	[Fact]
	public void RemoveLifecycleSource_OfAType_RemovesTheRegistrationByTypeOnly()
	{
		// Arrange
		FirstLifecycleSource instance = new("second-server");

		// Act
		ServiceCollection services = Register(state => state
			.AddLifecycleSource<FirstLifecycleSource>()
			.AddLifecycleSource(instance)
			.AddLifecycleSource<SecondLifecycleSource>()
			.RemoveLifecycleSource<FirstLifecycleSource>());

		// Assert
		Assert.Equal(["second-server", "second"], Sources(services).Select(static source => source.Name));
	}

	/// <summary>
	/// Verifies that removing an instance takes that instance away and no other.
	/// </summary>
	[Fact]
	public void RemoveLifecycleSource_OfAnInstance_RemovesThatInstanceOnly()
	{
		// Arrange
		FirstLifecycleSource one = new("one");
		FirstLifecycleSource two = new("two");

		// Act
		ServiceCollection services = Register(state => state.AddLifecycleSource(one).AddLifecycleSource(two).AddLifecycleSource<SecondLifecycleSource>().RemoveLifecycleSource(one));

		// Assert
		Assert.Equal(["two", "second"], Sources(services).Select(static source => source.Name));
	}

	/// <summary>
	/// Verifies that a source that was removed can be added again.
	/// </summary>
	[Fact]
	public void AddLifecycleSource_AfterARemoval_RegistersAgain()
	{
		// Arrange
		FirstLifecycleSource instance = new("one");

		// Act
		ServiceCollection services = Register(state => state
			.AddLifecycleSource<SecondLifecycleSource>()
			.RemoveLifecycleSource<SecondLifecycleSource>()
			.AddLifecycleSource<SecondLifecycleSource>()
			.AddLifecycleSource(instance)
			.RemoveLifecycleSource(instance)
			.AddLifecycleSource(instance));

		// Assert
		Assert.Equal(["second", "one"], Sources(services).Select(static source => source.Name));
	}

	/// <summary>
	/// Verifies that a detailed source is registered like any other and keeps its second interface, which is how a report finds the skipped rows.
	/// </summary>
	[Fact]
	public void AddLifecycleSource_OfADetailedSource_RegistersItAsADetailedSource()
	{
		// Act
		ServiceCollection services = Register(static state => state.AddLifecycleSource<DetailedLifecycleSource>());

		// Assert
		_ = Assert.IsAssignableFrom<IDetailedDeviceLifecycleSource>(Assert.Single(Sources(services)));
	}

	/// <summary>
	/// Verifies that the verbs refuse a missing source.
	/// </summary>
	[Fact]
	public void LifecycleVerbs_WithoutASource_Throw()
	{
		// Act and Assert
		_ = Register(static state =>
		{
			_ = Assert.Throws<ArgumentNullException>("source", () => state.AddLifecycleSource(null!));
			_ = Assert.Throws<ArgumentNullException>("source", () => state.RemoveLifecycleSource(null!));
		});
	}

	/// <summary>
	/// Verifies that the verbs refuse a missing builder.
	/// </summary>
	[Fact]
	public void LifecycleVerbs_WithoutABuilder_Throw()
	{
		// Arrange
		IStateBuilder builder = null!;
		FirstLifecycleSource source = new("one");

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>("builder", () => builder.AddLifecycleSource<FirstLifecycleSource>());
		_ = Assert.Throws<ArgumentNullException>("builder", () => builder.AddLifecycleSource(source));
		_ = Assert.Throws<ArgumentNullException>("builder", () => builder.RemoveLifecycleSource<FirstLifecycleSource>());
		_ = Assert.Throws<ArgumentNullException>("builder", () => builder.RemoveLifecycleSource(source));
	}

	/// <summary>
	/// Verifies that the verbs pass the feature-verb contract of NetTiller: idempotent additions, removals that are information, the order of the items and the owner on every record.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Theory]
	[MemberData(nameof(VerbScenarios))]
	public Task VerbScenario_OnTheLifecycleVerbs_Passes(string scenario) => FeatureVerbContractScenarios.Find(scenario).RunAsync(new VerbHarness(), Ct);

	private abstract class StubLifecycleSource(string name) : IDeviceLifecycleSource
	{
		public string Name { get; } = name;

		public IAsyncEnumerable<DeviceLifecycleRecord> ListAsync(CancellationToken cancellationToken) => AsyncEnumerable.Empty<DeviceLifecycleRecord>();
	}

	private sealed class FirstLifecycleSource(string name) : StubLifecycleSource(name)
	{
		public FirstLifecycleSource()
			: this("first")
		{
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container from its type.")]
	private sealed class SecondLifecycleSource() : StubLifecycleSource("second");

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container from its type.")]
	private sealed class DetailedLifecycleSource() : StubLifecycleSource("detailed"), IDetailedDeviceLifecycleSource
	{
		public Task<LifecycleListing> ListDetailedAsync(CancellationToken cancellationToken) => Task.FromResult(new LifecycleListing { Records = [] });
	}

	private static class VendorOne
	{
		[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container from its type.")]
		internal sealed class FeedSource() : StubLifecycleSource("vendor-one");
	}

	private static class VendorTwo
	{
		[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container from its type.")]
		internal sealed class FeedSource() : StubLifecycleSource("vendor-two");
	}

	private sealed class VerbHarness : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = "lifecycle-source",
				Scope = FeatureScope.Container,
				Owner = PACKAGE,
				Keys = [nameof(FirstLifecycleSource), nameof(SecondLifecycleSource)],
				Add = static (builder, key) => _ = builder.ConfigureState(state => _ = key == nameof(FirstLifecycleSource)
					? state.AddLifecycleSource<FirstLifecycleSource>()
					: state.AddLifecycleSource<SecondLifecycleSource>()),
				Remove = static (builder, key) => _ = builder.ConfigureState(state => _ = key == nameof(FirstLifecycleSource)
					? state.RemoveLifecycleSource<FirstLifecycleSource>()
					: state.RemoveLifecycleSource<SecondLifecycleSource>()),
				Owns = static (services, key, _) => services.Any(descriptor => !descriptor.IsKeyedService && descriptor.ServiceType == typeof(IDeviceLifecycleSource) && descriptor.ImplementationType?.Name == key),
			},
		];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}
	}
}
