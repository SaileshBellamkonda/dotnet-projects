// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="FeatureRegistrations"/>, the record a package keeps of what one item registered, so that its removal takes out exactly that.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureRegistrationsTests
{
	/// <summary>
	/// Verifies that a collection without a marker has none to find and nothing to remove.
	/// </summary>
	[Fact]
	public void FindAndRemove_WithoutAMarker_ReturnNothing()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton("kept");

		// Act and Assert
		Assert.Null(FeatureRegistrations.Find<ItemRegistrations>(services));
		Assert.False(FeatureRegistrations.Remove<ItemRegistrations>(services));
		_ = Assert.Single(services);
	}

	/// <summary>
	/// Verifies that the removal takes out what was recorded and the marker, and leaves what was registered before and after.
	/// </summary>
	[Fact]
	public void Remove_TakesOutWhatWasRecordedAndTheMarker()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton("before");
		ItemRegistrations registrations = new();
		registrations.Record(services, static added => added.AddSingleton(new Uri("urn:one")).AddSingleton(new Version(1, 0)));
		_ = services.AddSingleton(registrations);
		_ = services.AddSingleton(TimeProvider.System);

		// Act
		ItemRegistrations? found = FeatureRegistrations.Find<ItemRegistrations>(services);
		bool removed = FeatureRegistrations.Remove<ItemRegistrations>(services);

		// Assert
		Assert.Same(registrations, found);
		Assert.True(removed);
		Assert.Equal([typeof(string), typeof(TimeProvider)], services.Select(static descriptor => descriptor.ServiceType));
	}

	/// <summary>
	/// Verifies that a later record adds to the earlier one, as a change of an item that is in force does.
	/// </summary>
	[Fact]
	public void Record_AgainAddsToTheRecord()
	{
		// Arrange
		ServiceCollection services = new();
		ItemRegistrations registrations = new();
		registrations.Record(services, static added => added.AddSingleton(new Uri("urn:one")));
		_ = services.AddSingleton(registrations);
		registrations.Record(services, static added => added.AddSingleton(new Version(1, 0)));

		// Act
		bool removed = FeatureRegistrations.Remove<ItemRegistrations>(services);

		// Assert
		Assert.True(removed);
		Assert.Empty(services);
	}

	/// <summary>
	/// Verifies that the registrations every package shares and registers once stay: the open generic services of the options and the startup validator.
	/// </summary>
	[Fact]
	public void Remove_KeepsTheSharedRegistrations()
	{
		// Arrange
		ServiceCollection services = new();
		ItemRegistrations registrations = new();
		registrations.Record(services, static added => added.AddOptions<NetTillerOptions>().ValidateOnStart());
		_ = services.AddSingleton(registrations);

		// Act
		_ = FeatureRegistrations.Remove<ItemRegistrations>(services);

		// Assert
		Assert.Contains(services, static descriptor => descriptor.ServiceType == typeof(IStartupValidator));
		Assert.Contains(services, static descriptor => descriptor.ServiceType == typeof(IOptions<>));
		Assert.All(services, static descriptor => Assert.True(descriptor.ServiceType.IsGenericTypeDefinition || descriptor.ServiceType == typeof(IStartupValidator), descriptor.ServiceType.Name));
	}

	/// <summary>
	/// Verifies the guards of the three members.
	/// </summary>
	[Fact]
	public void Members_WithoutAnArgument_Throw()
	{
		// Arrange
		ServiceCollection services = new();
		ItemRegistrations registrations = new();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureRegistrations.Find<ItemRegistrations>(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureRegistrations.Remove<ItemRegistrations>(null!));
		_ = Assert.Throws<ArgumentNullException>(() => registrations.Record(null!, static _ => { }));
		_ = Assert.Throws<ArgumentNullException>(() => registrations.Record(services, null!));
	}

	private sealed class ItemRegistrations : FeatureRegistrations;
}
