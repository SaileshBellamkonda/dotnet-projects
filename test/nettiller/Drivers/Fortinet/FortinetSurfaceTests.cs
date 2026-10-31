// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Tests of what the Fortinet package shows to other assemblies: its two verb classes and nothing else, with the driver, its platform data and its log block kept internal, what the package refers to, what the core grants the package tests (nothing), and the
/// names that the core no longer holds because they moved into the package.
/// </summary>
/// <remarks>
/// The pins are literal on purpose: widening the surface later is not a breaking change while narrowing it is.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FortinetSurfaceTests
{
	private const BindingFlags DECLARED = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private const BindingFlags ANY_STATIC = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

	private static readonly Assembly _package = typeof(FortinetDriverExtensions).Assembly;

	private static readonly Assembly _core = typeof(DeviceDriver).Assembly;

	/// <summary>
	/// Verifies that the driver class stays internal: it is reached through the registry by the key of its platform, never by its type.
	/// </summary>
	[Fact]
	public void Driver_OfThePackage_IsNotVisible()
	{
		// Act
		Type? type = _package.GetType("GoldBull.NetTiller.Drivers.Fortinet.FortinetDriver");

		// Assert
		Assert.NotNull(type);
		Assert.False(type.IsVisible);
		Assert.DoesNotContain(type, _package.GetExportedTypes());
	}

	/// <summary>
	/// Verifies that the data and helper classes of the package stay internal: the platform description, the configuration rules, the port-state profile, the block helper and the log block are the business of the package and of the tests it grants.
	/// </summary>
	/// <param name="name">The simple name of the type.</param>
	[Theory]
	[InlineData("FortinetPlatform")]
	[InlineData("FortinetConfigData")]
	[InlineData("FortinetPortStateProfile")]
	[InlineData("FortinetBlocks")]
	[InlineData("FortinetLogBlock")]
	public void DataAndHelperClasses_OfThePackage_AreNotVisible(string name)
	{
		// Act
		Type? type = _package.GetType("GoldBull.NetTiller.Drivers.Fortinet." + name);

		// Assert
		Assert.NotNull(type);
		Assert.False(type.IsVisible);
		Assert.DoesNotContain(type, _package.GetExportedTypes());
	}

	/// <summary>
	/// Verifies that the paging step of the driver is neither public nor protected, so it is not a member that a driver in another assembly could reach or override: it is internal to the package and to the tests it grants.
	/// </summary>
	[Fact]
	public void PagingStep_OfTheDriver_IsNotPublicOrProtected()
	{
		// Arrange
		Type driver = Assert.IsAssignableFrom<Type>(_package.GetType("GoldBull.NetTiller.Drivers.Fortinet.FortinetDriver"));

		// Act
		MethodInfo[] declared = [.. driver.GetMethods(DECLARED).Where(static candidate => candidate.Name == "TurnPagingOffAsync")];

		// Assert
		MethodInfo paging = Assert.Single(declared);
		Assert.False(paging.IsPublic || paging.IsFamily || paging.IsFamilyOrAssembly);
		Assert.True(paging.IsAssembly);
	}

	/// <summary>
	/// Verifies that the package exports exactly its two verb classes: the one on the drivers scope and the one on the templates scope.
	/// </summary>
	[Fact]
	public void Package_Exports_ExactlyTheTwoVerbClasses()
	{
		// Act
		string[] exported = [.. _package.GetExportedTypes().Select(static type => type.FullName ?? type.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"GoldBull.NetTiller.Drivers.Fortinet.FortinetDriverExtensions",
				"GoldBull.NetTiller.Drivers.Fortinet.FortinetTemplateExtensions",
			],
			exported);
	}

	/// <summary>
	/// Verifies that each verb class is a public static class (abstract and sealed in the metadata), so that its verbs are extension methods and no instance of it exists.
	/// </summary>
	/// <param name="name">The full name of the verb class.</param>
	[Theory]
	[InlineData("GoldBull.NetTiller.Drivers.Fortinet.FortinetDriverExtensions")]
	[InlineData("GoldBull.NetTiller.Drivers.Fortinet.FortinetTemplateExtensions")]
	public void VerbClasses_OfThePackage_ArePublicStatic(string name)
	{
		// Act
		Type? type = _package.GetType(name);

		// Assert
		Assert.NotNull(type);
		Assert.True(type.IsPublic);
		Assert.True(type.IsAbstract && type.IsSealed);
	}

	/// <summary>
	/// Verifies that the package refers to no NetTiller assembly but NetTiller.Core and NetTiller.Profiles: a vendor package reaches its product through the core and the profiles package only. The foundation assemblies that the compiler adds because the core hands
	/// their types on (the log-event ranges, the type kit) are not judged here.
	/// </summary>
	[Fact]
	public void Package_ReferencesNoNetTillerAssemblyButTheCoreAndTheProfiles()
	{
		// Act
		string[] referenced = [.. _package.GetReferencedAssemblies().Select(static reference => reference.Name ?? string.Empty).Where(static name => name.StartsWith("GoldBull.NetTiller.", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["GoldBull.NetTiller.Core", "GoldBull.NetTiller.Profiles"], referenced);
	}

	/// <summary>
	/// Verifies that the core grants no internals to the test project of this package: the tests reach the package through its verbs and through what the package itself grants, and the internals of the core stay with the core and its own tests.
	/// </summary>
	[Fact]
	public void Core_GrantsNoInternalsToThePackageOrItsTests()
	{
		// Act
		string[] grants = [.. _core.GetCustomAttributes<InternalsVisibleToAttribute>().Select(static attribute => attribute.AssemblyName)];

		// Assert
		Assert.NotEmpty(grants);
		Assert.DoesNotContain(grants, static grant => grant.Contains("Drivers.Fortinet", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the package grants internals to its own test project and to no other assembly.
	/// </summary>
	[Fact]
	public void Package_GrantsInternalsToItsTestProjectOnly()
	{
		// Act
		string[] grants = [.. _package.GetCustomAttributes<InternalsVisibleToAttribute>().Select(static attribute => attribute.AssemblyName).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["GoldBull.NetTiller.Drivers.Fortinet.Tests"], grants);
	}

	/// <summary>
	/// Verifies that the core no longer holds what moved into the package: the driver class (public before the move), the well-known name of the family, the family flag, and the detection fingerprint of the platform.
	/// </summary>
	[Fact]
	public void Core_NoLongerHoldsTheNamesThatMovedIntoThePackage()
	{
		// Act
		Type[] coreTypes = _core.GetTypes();
		Type? detection = _core.GetType("GoldBull.NetTiller.Core.Detection.PlatformDetection");
		Type? family = _core.GetType("GoldBull.NetTiller.Core.Configuration.ConfigFamily");

		// Assert
		Assert.DoesNotContain(coreTypes, static type => type.Name is "FortinetDriver" or "FortinetBlocks" or "FortinetPlatform" or "FortinetPortStateProfile");
		Assert.Null(typeof(ConfigFamilyId).GetField("FortiOs", ANY_STATIC));
		Assert.Empty(detection?.GetMember("Fortinet", ANY_STATIC) ?? []);
		Assert.NotNull(family);
		Assert.DoesNotContain("FortiOs", Enum.GetNames(family));
	}
}
