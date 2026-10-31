// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of what the Cisco package shows to other assemblies: its two verb classes and nothing else, with the drivers, the platform data, the config data, the port-state profiles, the file-transfer command set and the log block kept internal, the ten verbs with their
/// signatures, what the package refers to (the core and the profiles, no other vendor), what the core grants the package tests (nothing), what the package grants (its own tests), and the names that the core no longer holds because they moved into the package.
/// </summary>
/// <remarks>
/// The pins are literal on purpose: widening the surface later is not a breaking change while narrowing it is.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoSurfaceTests
{
	private const string NAMESPACE = "GoldBull.NetTiller.Drivers.Cisco.";

	private const BindingFlags DECLARED = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private const BindingFlags ANY_STATIC = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

	private static readonly Assembly _package = typeof(CiscoDriverExtensions).Assembly;

	private static readonly Assembly _core = typeof(DeviceDriver).Assembly;

	/// <summary>
	/// Verifies that the four driver classes stay internal and sealed, each derived from the driver class of the core directly: they are reached through the registry by the key of their platform, never by their type.
	/// </summary>
	/// <param name="name">The simple name of the driver type.</param>
	[Theory]
	[InlineData("CiscoIosDriver")]
	[InlineData("CiscoXrDriver")]
	[InlineData("CiscoNxosDriver")]
	[InlineData("CiscoAsaDriver")]
	public void Drivers_OfThePackage_AreNotVisibleAndSealed(string name)
	{
		// Act
		Type? type = _package.GetType(NAMESPACE + name);

		// Assert
		Assert.NotNull(type);
		Assert.False(type.IsVisible);
		Assert.DoesNotContain(type, _package.GetExportedTypes());
		Assert.True(type.IsSealed);
		Assert.False(type.IsAbstract);
		Assert.Equal(typeof(DeviceDriver), type.BaseType);
	}

	/// <summary>
	/// Verifies that the data and helper classes of the package stay internal: the platform descriptions and the block of building they share, the configuration data, the port-state profiles, the commit options of IOS XR, the command set of the IOS file transfer and the log block
	/// are the business of the package and of the tests it grants.
	/// </summary>
	/// <param name="name">The simple name of the type.</param>
	[Theory]
	[InlineData("CiscoPlatform")]
	[InlineData("CiscoIosPlatform")]
	[InlineData("CiscoXrPlatform")]
	[InlineData("CiscoNxosPlatform")]
	[InlineData("CiscoAsaPlatform")]
	[InlineData("CiscoConfigData")]
	[InlineData("CiscoIosPortStateProfile")]
	[InlineData("CiscoXrPortStateProfile")]
	[InlineData("CiscoNxosPortStateProfile")]
	[InlineData("CiscoAsaPortStateProfile")]
	[InlineData("CiscoPortStatePatterns")]
	[InlineData("CiscoXrCommitOptions")]
	[InlineData("CiscoIosFileTransferCommandSet")]
	[InlineData("CiscoLogBlock")]
	public void DataAndHelperClasses_OfThePackage_AreNotVisible(string name)
	{
		// Act
		Type? type = _package.GetType(NAMESPACE + name);

		// Assert
		Assert.NotNull(type);
		Assert.False(type.IsVisible);
		Assert.DoesNotContain(type, _package.GetExportedTypes());
	}

	/// <summary>
	/// Verifies that the command set of the IOS file transfer is a sealed class of the file-transfer base of the core, so a host reaches it only through the registry, and that the message helper of the ASA driver is private: no member of the package that writes a log message is
	/// visible to another class, so the id of the block is written from the one place that owns it.
	/// </summary>
	[Fact]
	public void CommandSetAndLogHelper_OfThePackage_AreSealedAndPrivate()
	{
		// Arrange
		Type commandSet = Assert.IsAssignableFrom<Type>(_package.GetType(NAMESPACE + "CiscoIosFileTransferCommandSet"));
		Type driver = Assert.IsAssignableFrom<Type>(_package.GetType(NAMESPACE + "CiscoAsaDriver"));

		// Act
		MethodInfo? ignored = driver.GetMethod("IgnoredFailure", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
		MethodInfo? message = driver.GetMethod("LogIgnoredFailure", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);

		// Assert
		Assert.True(commandSet.IsSealed);
		Assert.Equal(typeof(FileTransferCommandSet), commandSet.BaseType);
		Assert.NotNull(ignored);
		Assert.True(ignored.IsPrivate);
		Assert.NotNull(message);
		Assert.True(message.IsPrivate);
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
				"GoldBull.NetTiller.Drivers.Cisco.CiscoDriverExtensions",
				"GoldBull.NetTiller.Drivers.Cisco.CiscoTemplateExtensions",
			],
			exported);
	}

	/// <summary>
	/// Verifies that each verb class is a public static class (abstract and sealed in the metadata), so that its verbs are extension methods and no instance of it exists.
	/// </summary>
	/// <param name="name">The full name of the verb class.</param>
	[Theory]
	[InlineData("GoldBull.NetTiller.Drivers.Cisco.CiscoDriverExtensions")]
	[InlineData("GoldBull.NetTiller.Drivers.Cisco.CiscoTemplateExtensions")]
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
	/// Verifies that the public verbs of the package are exactly the ten verbs of the drivers scope (an add and a remove for each of the four drivers, and an add and a remove for the four together) and the eighteen verbs of the templates scope (add, remove, update one template and remove one template for each of the four platforms, and an add and a remove for the four packs together), each an extension method that takes its scope and returns it, so a verb
	/// added or lost is a deliberate change of this test.
	/// </summary>
	[Fact]
	public void Verbs_OfThePackage_AreTheTenDriverVerbsAndTheEighteenTemplateVerbsWithTheirSignatures()
	{
		// Act
		MethodInfo[] methods = [.. _package.GetExportedTypes().SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))];
		string[] verbs = [.. methods.Select(static method => method.DeclaringType!.Name + "." + method.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"CiscoDriverExtensions.AddCiscoAsaDriver",
				"CiscoDriverExtensions.AddCiscoDrivers",
				"CiscoDriverExtensions.AddCiscoIosDriver",
				"CiscoDriverExtensions.AddCiscoNxosDriver",
				"CiscoDriverExtensions.AddCiscoXrDriver",
				"CiscoDriverExtensions.RemoveCiscoAsaDriver",
				"CiscoDriverExtensions.RemoveCiscoDrivers",
				"CiscoDriverExtensions.RemoveCiscoIosDriver",
				"CiscoDriverExtensions.RemoveCiscoNxosDriver",
				"CiscoDriverExtensions.RemoveCiscoXrDriver",
				"CiscoTemplateExtensions.AddCiscoAsaTemplates",
				"CiscoTemplateExtensions.AddCiscoIosTemplates",
				"CiscoTemplateExtensions.AddCiscoNxosTemplates",
				"CiscoTemplateExtensions.AddCiscoTemplates",
				"CiscoTemplateExtensions.AddCiscoXrTemplates",
				"CiscoTemplateExtensions.RemoveCiscoAsaTemplate",
				"CiscoTemplateExtensions.RemoveCiscoAsaTemplates",
				"CiscoTemplateExtensions.RemoveCiscoIosTemplate",
				"CiscoTemplateExtensions.RemoveCiscoIosTemplates",
				"CiscoTemplateExtensions.RemoveCiscoNxosTemplate",
				"CiscoTemplateExtensions.RemoveCiscoNxosTemplates",
				"CiscoTemplateExtensions.RemoveCiscoTemplates",
				"CiscoTemplateExtensions.RemoveCiscoXrTemplate",
				"CiscoTemplateExtensions.RemoveCiscoXrTemplates",
				"CiscoTemplateExtensions.UpdateCiscoAsaTemplate",
				"CiscoTemplateExtensions.UpdateCiscoIosTemplate",
				"CiscoTemplateExtensions.UpdateCiscoNxosTemplate",
				"CiscoTemplateExtensions.UpdateCiscoXrTemplate",
			],
			verbs);
		Assert.All(methods, static method =>
		{
			Assert.True(method.IsDefined(typeof(ExtensionAttribute), inherit: false));
			Assert.False(method.IsGenericMethodDefinition);
			ParameterInfo scope = method.GetParameters()[0];
			Assert.Equal(method.ReturnType, scope.ParameterType);
		});
		MethodInfo[] driverVerbs = [.. methods.Where(static method => method.DeclaringType!.Name == "CiscoDriverExtensions")];
		MethodInfo[] templateVerbs = [.. methods.Where(static method => method.DeclaringType!.Name == "CiscoTemplateExtensions")];
		Assert.All(driverVerbs, static method =>
		{
			Assert.Equal(typeof(IDriversBuilder), method.ReturnType);
			ParameterInfo parameter = Assert.Single(method.GetParameters());
			Assert.Equal("drivers", parameter.Name);
		});
		Assert.All(templateVerbs, static method =>
		{
			Assert.Equal(typeof(ITemplatesBuilder), method.ReturnType);
			Assert.Equal("templates", method.GetParameters()[0].Name);
		});
		Assert.Equal(10, driverVerbs.Length);
		Assert.Equal(18, templateVerbs.Length);
		Assert.Equal(28, methods.Length);
	}

	/// <summary>
	/// Verifies that the package refers to no NetTiller assembly but NetTiller.Core and NetTiller.Profiles, and to no assembly of another vendor or of its own tests: a vendor package reaches its product through the core and the profiles package only. The foundation assemblies
	/// that the compiler adds because the core hands their types on (the log-event ranges, the type kit) are not judged here.
	/// </summary>
	[Fact]
	public void Package_ReferencesNoNetTillerAssemblyButTheCoreAndTheProfiles()
	{
		// Act
		string[] referenced = [.. _package.GetReferencedAssemblies().Select(static reference => reference.Name ?? string.Empty).Where(static name => name.StartsWith("GoldBull.NetTiller.", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["GoldBull.NetTiller.Core", "GoldBull.NetTiller.Profiles"], referenced);
		Assert.DoesNotContain(referenced, static name => name.StartsWith("GoldBull.NetTiller.Drivers", StringComparison.Ordinal));
		Assert.DoesNotContain(referenced, static name => name.EndsWith(".Tests", StringComparison.Ordinal));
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
		Assert.DoesNotContain(grants, static grant => grant.Contains("Drivers.Cisco", StringComparison.Ordinal));
		Assert.DoesNotContain(grants, static grant => grant.Contains("Cisco", StringComparison.Ordinal));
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
		Assert.Equal(["GoldBull.NetTiller.Drivers.Cisco.Tests"], grants);
	}

	/// <summary>
	/// Verifies that the core no longer holds what moved into the package: the driver classes and the commit options of IOS XR (public before the move), the platform descriptions of the four platforms, the port-state profiles, the command set of the IOS file transfer, the
	/// well-known names of the four families (<c>Ios</c>, <c>IosXr</c>, <c>NxOs</c> and <c>Asa</c>) and the family flags of the four families; the core exports no type with a Cisco name, and keeps only the internal building block that its
	/// platform of Arista shares.
	/// </summary>
	[Fact]
	public void Core_NoLongerHoldsTheNamesThatMovedIntoThePackage()
	{
		// Act
		Type[] coreTypes = _core.GetTypes();
		Type? family = _core.GetType("GoldBull.NetTiller.Core.Configuration.ConfigFamily");

		// Assert
		Assert.DoesNotContain(coreTypes, static type => type.Name is "CiscoIosDriver" or "CiscoXrDriver" or "CiscoNxosDriver" or "CiscoAsaDriver" or "CiscoXrCommitOptions" or "CiscoIosPlatform" or "CiscoXrPlatform" or "CiscoNxosPlatform" or "CiscoAsaPlatform" or "CiscoIosPortStateProfile" or "CiscoXrPortStateProfile" or "CiscoNxosPortStateProfile" or "CiscoAsaPortStateProfile" or "CiscoPortStatePatterns" or "CiscoIosFileTransferCommandSet");
		Assert.DoesNotContain(_core.GetExportedTypes(), static type => type.Name.StartsWith("Cisco", StringComparison.Ordinal));
		Assert.All((string[])["Ios", "IosXr", "NxOs", "Asa"], name =>
		{
			Assert.Null(typeof(ConfigFamilyId).GetField(name, ANY_STATIC));
			Assert.Null(typeof(ConfigFamilyId).GetProperty(name, ANY_STATIC));
		});
		string[] familyNames = family is null ? [] : Enum.GetNames(family);
		Assert.DoesNotContain(familyNames, static name => name is "Ios" or "IosXr" or "NxOs" or "Asa");
	}

	/// <summary>
	/// Verifies that the package has exactly one log method, the one of the best-effort step of the ASA driver, so it owns the one block of event ids that the log block names and no other: every method of any type of the assembly that carries the attribute of a
	/// source-generated log message is the one that the driver declares.
	/// </summary>
	[Fact]
	public void Package_HasExactlyOneLoggerMessageMethod_OfTheAsaDriver()
	{
		// Act
		MethodInfo[] logMethods =
		[
			.. _package.GetTypes()
				.SelectMany(static type => type.GetMethods(DECLARED))
				.Where(static method => method.GetCustomAttributesData().Any(static data => data.AttributeType.Name.EndsWith("LoggerMessageAttribute", StringComparison.Ordinal))),
		];

		// Assert
		MethodInfo only = Assert.Single(logMethods);
		Assert.Equal("CiscoAsaDriver", only.DeclaringType!.Name);
		Assert.Equal("LogIgnoredFailure", only.Name);
	}
}
