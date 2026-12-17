// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class DefaultSetTests
{
	#region Applying the groups

	/// <summary>
	/// Verifies that the first call applies every group once, in the order of the set, and that a group of the container is applied through a builder without a name.
	/// </summary>
	[Fact]
	public void AddNetTiller_FirstCall_AppliesEveryGroupOnceInTheOrderOfTheSet()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);

		// Act
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal(
			["apply container-removable -", "apply domain-removable -", "apply exclusive-default -", "apply security -"],
			probe.Events);
	}

	/// <summary>
	/// Verifies that a later call for the same credential domain applies nothing, whoever makes it: this is what lets the step layers call <c>AddNetTiller</c> themselves.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledAgainForTheSameDomain_NeverAppliesAGroupAgain()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);
		int applied = probe.Events.Count;

		// Act
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(Options());
		_ = services.AddNetTiller(serviceKey: LAB);

		// Assert
		Assert.Equal(applied, probe.Events.Count);
		Assert.Equal([UNKEYED], MarkersOf(services, CONTAINER_REMOVABLE));
		Assert.Equal([UNKEYED, LAB], MarkersOf(services, DOMAIN_REMOVABLE));
	}

	/// <summary>
	/// Verifies that when the first call is for a key, the groups of the container are still applied once and through a builder without a name, and the groups of a domain are applied for that key only.
	/// </summary>
	[Fact]
	public void AddNetTiller_FirstCallForAKey_AppliesTheContainerGroupsOnceAndTheDomainGroupForThatKey()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);

		// Act
		_ = services.AddNetTiller(serviceKey: LAB);

		// Assert
		Assert.Equal(
			["apply container-removable -", "apply domain-removable lab", "apply exclusive-default -", "apply security -"],
			probe.Events);
		Assert.Equal([UNKEYED], MarkersOf(services, CONTAINER_REMOVABLE));
		Assert.Equal([LAB], MarkersOf(services, DOMAIN_REMOVABLE));
	}

	/// <summary>
	/// Verifies that a domain group is applied once for each key, the default domain being one of them, and that a group of the container is not applied again for any of them.
	/// </summary>
	[Fact]
	public void AddNetTiller_ForSeveralKeys_AppliesADomainGroupOncePerKeyAndAContainerGroupOnce()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);

		// Act
		_ = services.AddNetTiller(serviceKey: LAB);
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: "edge");
		_ = services.AddNetTiller(serviceKey: LAB);
		_ = services.AddNetTiller(serviceKey: "Edge");

		// Assert
		Assert.Equal([UNKEYED], MarkersOf(services, CONTAINER_REMOVABLE));
		Assert.Equal([UNKEYED], MarkersOf(services, EXCLUSIVE_DEFAULT));
		Assert.Equal([UNKEYED, "Edge", "edge", LAB], MarkersOf(services, DOMAIN_REMOVABLE));
	}

	/// <summary>
	/// Verifies that a blank service key is the default domain, so it neither applies the groups of a domain a second time nor names a domain of its own.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithABlankKeyAfterTheDefaultDomain_AppliesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);
		_ = services.AddNetTiller();
		int applied = probe.Events.Count;

		// Act
		_ = services.AddNetTiller(serviceKey: " ");

		// Assert
		Assert.Equal(applied, probe.Events.Count);
	}

	/// <summary>
	/// Verifies that a group that throws while it is applied is not applied again by the next call, so a partial application is never repeated, and that the groups behind it are applied by the next call.
	/// </summary>
	[Fact]
	public void AddNetTiller_WhenAGroupThrows_NeverAppliesItAgain()
	{
		// Arrange
		ServiceCollection services = new();
		int attempts = 0;
		List<string> later = [];
		_ = DefaultSet.For(
			services,
			[
				new("throws", FeatureScope.Container, _ =>
				{
					attempts++;
					throw new InvalidOperationException("The group failed.");
				}),
				new("later", FeatureScope.Container, builder => later.Add(builder.Name ?? UNKEYED)),
			]);

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => services.AddNetTiller());
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal("The group failed.", failure.Message);
		Assert.Equal(1, attempts);
		Assert.Equal([UNKEYED], later);
	}

	/// <summary>
	/// Verifies that the groups are applied after the services of NetTiller that the call registers and before anything the host adds afterwards, so a verb of the host applies after the defaults, in the order of the calls.
	/// </summary>
	[Fact]
	public void AddNetTiller_ThenAHostRegistration_PutsTheDefaultsBeforeTheHostInTheCollection()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);

		// Act
		_ = services.AddNetTiller();
		_ = services.AddSingleton(new Marker("host", null));
		_ = services.AddNetTiller();

		// Assert
		List<string> order = [.. services.Select(MarkerOf).OfType<Marker>().Select(static marker => marker.Group)];
		Assert.Equal([CONTAINER_REMOVABLE, DOMAIN_REMOVABLE, EXCLUSIVE_DEFAULT, SECURITY, "host"], order);
	}

	#endregion
}
