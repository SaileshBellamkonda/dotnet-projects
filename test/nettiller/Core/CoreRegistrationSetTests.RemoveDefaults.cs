// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class CoreRegistrationSetTests
{
	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> removes the fleet runner: it is registered after <c>AddNetTiller</c>, gone after the removal, and not resolvable.
	/// </summary>
	[Fact]
	public void RemoveDefaults_AfterAddNetTiller_RemovesTheFleetRunner()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		int before = FleetRunnerRegistrations(services, null);

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Equal(1, before);
		Assert.Equal(0, FleetRunnerRegistrations(services, null));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Null(provider.GetService<FleetRunner>());
	}

	/// <summary>
	/// Verifies that a second <c>RemoveDefaults</c> changes nothing, and that a later <c>AddNetTiller</c>, such as the one the step layers make, does not bring the fleet runner back.
	/// </summary>
	[Fact]
	public void RemoveDefaults_CalledTwiceAndFollowedByAddNetTiller_KeepsTheFleetRunnerOut()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller().RemoveDefaults();

		// Act
		_ = builder.RemoveDefaults();
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal(0, FleetRunnerRegistrations(services, null));
	}

	/// <summary>
	/// Verifies that the removal is made for the credential domain of the builder, as for the other groups of a credential domain: the default builder leaves the runner of a keyed domain, and the builder of the key removes it.
	/// </summary>
	[Fact]
	public void RemoveDefaults_OnTheDefaultBuilder_LeavesTheFleetRunnerOfAKeyedDomain()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder defaults = services.AddNetTiller();
		INetTillerBuilder keyed = services.AddNetTiller(serviceKey: SERVICE_KEY);

		// Act
		_ = defaults.RemoveDefaults();
		int afterDefault = FleetRunnerRegistrations(services, SERVICE_KEY);
		_ = keyed.RemoveDefaults();

		// Assert
		Assert.Equal(1, afterDefault);
		Assert.Equal(0, FleetRunnerRegistrations(services, null));
		Assert.Equal(0, FleetRunnerRegistrations(services, SERVICE_KEY));
	}

	/// <summary>
	/// Verifies that a fleet runner that the host registered before <c>AddNetTiller</c> keeps its place: the default group adds none, and <c>RemoveDefaults</c> leaves the host's registration alone.
	/// </summary>
	[Fact]
	public void RemoveDefaults_WithAFleetRunnerOfTheHost_LeavesTheRegistrationOfTheHost()
	{
		// Arrange
		FleetRunner own = new(new FleetClientDouble());
		ServiceCollection services = new();
		_ = services.AddSingleton(own);
		INetTillerBuilder builder = services.AddNetTiller();
		int added = FleetRunnerRegistrations(services, null);

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Equal(1, added);
		Assert.Equal(1, FleetRunnerRegistrations(services, null));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Same(own, provider.GetRequiredService<FleetRunner>());
	}

	/// <summary>
	/// Verifies that a fleet runner that the host registered for a service key before <c>AddNetTiller</c> keeps its place: the default group adds none for that key, and <c>RemoveDefaults</c> of the builder of the key leaves the registration of the host alone.
	/// </summary>
	[Fact]
	public void RemoveDefaults_WithAKeyedFleetRunnerOfTheHost_LeavesTheRegistrationOfTheHost()
	{
		// Arrange
		FleetRunner own = new(new FleetClientDouble());
		ServiceCollection services = new();
		_ = services.AddKeyedSingleton(SERVICE_KEY, own);
		INetTillerBuilder builder = services.AddNetTiller(serviceKey: SERVICE_KEY);
		int added = FleetRunnerRegistrations(services, SERVICE_KEY);

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Equal(1, added);
		Assert.Equal(1, FleetRunnerRegistrations(services, SERVICE_KEY));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Same(own, provider.GetRequiredKeyedService<FleetRunner>(SERVICE_KEY));
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> takes out the registration that the group made and nothing else of the service type, also when the host registered a fleet runner by a factory after <c>AddNetTiller</c>: that registration is a factory too, and it stays
	/// the one that resolves.
	/// </summary>
	/// <param name="serviceKey">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void RemoveDefaults_WithAFleetRunnerOfTheHostMadeByAFactoryAfterAddNetTiller_RemovesOnlyTheRegistrationOfTheGroup(string? serviceKey)
	{
		// Arrange
		FleetRunner own = new(new FleetClientDouble());
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller(serviceKey: serviceKey);
		if (serviceKey is null)
		{
			_ = services.AddSingleton<FleetRunner>(_ => own);
		}
		else
		{
			_ = services.AddKeyedSingleton<FleetRunner>(serviceKey, (_, _) => own);
		}

		int registered = FleetRunnerRegistrations(services, serviceKey);

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Equal(2, registered);
		Assert.Equal(1, FleetRunnerRegistrations(services, serviceKey));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Same(own, serviceKey is null ? provider.GetRequiredService<FleetRunner>() : provider.GetRequiredKeyedService<FleetRunner>(serviceKey));
	}
}
