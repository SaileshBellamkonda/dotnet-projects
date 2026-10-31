// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Tests of what the Huawei package shows to other assemblies: its two verb classes and nothing else, with the drivers and the platform data kept internal, what the package refers to, what the core grants the package tests (nothing), the names that
/// the core no longer holds because they moved into the package, and the fact that the package has no log block and no log method.
/// </summary>
/// <remarks>
/// The pins are literal on purpose: widening the surface later is not a breaking change while narrowing it is. The package logs nothing, so a log method added later must reserve a block of event ids first; the tests of the absence fail on the first such method.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HuaweiSurfaceTests
{
	private const string NAMESPACE = "GoldBull.NetTiller.Drivers.Huawei.";

	private const BindingFlags DECLARED = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private const BindingFlags ANY_STATIC = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

	private static readonly Assembly _package = typeof(HuaweiDriverExtensions).Assembly;

	private static readonly Assembly _core = typeof(DeviceDriver).Assembly;

	/// <summary>
	/// Verifies that the two driver classes stay internal and sealed: they are reached through the registry by the key of their platform, never by their type.
	/// </summary>
	/// <param name="name">The simple name of the driver type.</param>
	[Theory]
	[InlineData("HuaweiDriver")]
	[InlineData("HuaweiVrpv8Driver")]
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
	/// Verifies that the data classes of the package stay internal: the platform descriptions, the configuration data and the port-state profile are the business of the package and of the tests it grants.
	/// </summary>
	/// <param name="name">The simple name of the type.</param>
	[Theory]
	[InlineData("HuaweiPlatform")]
	[InlineData("HuaweiVrpv8Platform")]
	[InlineData("HuaweiConfigData")]
	[InlineData("HuaweiPortStateProfile")]
	public void DataClasses_OfThePackage_AreNotVisible(string name)
	{
		// Act
		Type? type = _package.GetType(NAMESPACE + name);

		// Assert
		Assert.NotNull(type);
		Assert.False(type.IsVisible);
		Assert.DoesNotContain(type, _package.GetExportedTypes());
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
				"GoldBull.NetTiller.Drivers.Huawei.HuaweiDriverExtensions",
				"GoldBull.NetTiller.Drivers.Huawei.HuaweiTemplateExtensions",
			],
			exported);
	}

	/// <summary>
	/// Verifies that each verb class is a public static class (abstract and sealed in the metadata), so that its verbs are extension methods and no instance of it exists.
	/// </summary>
	/// <param name="name">The full name of the verb class.</param>
	[Theory]
	[InlineData("GoldBull.NetTiller.Drivers.Huawei.HuaweiDriverExtensions")]
	[InlineData("GoldBull.NetTiller.Drivers.Huawei.HuaweiTemplateExtensions")]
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
	/// Verifies that the public verbs of the package are exactly the six verbs of the drivers scope and the four verbs of the templates scope, each an extension method on its scope, so a verb added or lost is a deliberate change of this test.
	/// </summary>
	[Fact]
	public void Verbs_OfThePackage_AreTheSixDriverVerbsAndTheFourTemplateVerbs()
	{
		// Act
		string[] verbs = [.. _package.GetExportedTypes().SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)).Select(static method => method.DeclaringType!.Name + "." + method.Name).Order(StringComparer.Ordinal)];
		MethodInfo[] methods = [.. _package.GetExportedTypes().SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))];

		// Assert
		Assert.Equal(
			[
				"HuaweiDriverExtensions.AddHuaweiDriver",
				"HuaweiDriverExtensions.AddHuaweiDrivers",
				"HuaweiDriverExtensions.AddHuaweiVrpv8Driver",
				"HuaweiDriverExtensions.RemoveHuaweiDriver",
				"HuaweiDriverExtensions.RemoveHuaweiDrivers",
				"HuaweiDriverExtensions.RemoveHuaweiVrpv8Driver",
				"HuaweiTemplateExtensions.AddHuaweiTemplates",
				"HuaweiTemplateExtensions.RemoveHuaweiTemplate",
				"HuaweiTemplateExtensions.RemoveHuaweiTemplates",
				"HuaweiTemplateExtensions.UpdateHuaweiTemplate",
			],
			verbs);
		Assert.All(methods, static method => Assert.True(method.IsDefined(typeof(ExtensionAttribute), inherit: false)));
		Assert.Equal(6, methods.Count(static method => method.GetParameters()[0].ParameterType == typeof(IDriversBuilder)));
		Assert.Equal(4, methods.Count(static method => method.GetParameters()[0].ParameterType == typeof(ITemplatesBuilder)));
	}

	/// <summary>
	/// Verifies that the package refers to no NetTiller assembly but NetTiller.Core and NetTiller.Profiles: a vendor package reaches its product through the core and the profiles package only. The foundation assemblies that the compiler adds because the core hands
	/// their types on are not judged here.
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
		Assert.DoesNotContain(grants, static grant => grant.Contains("Drivers.Huawei", StringComparison.Ordinal));
		Assert.DoesNotContain(grants, static grant => grant.Contains("Huawei", StringComparison.Ordinal));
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
		Assert.Equal(["GoldBull.NetTiller.Drivers.Huawei.Tests"], grants);
	}

	/// <summary>
	/// Verifies that the core no longer holds what moved into the package: the driver classes (public before the move), the platform descriptions and the port-state profile, the well-known name of the family (<c>Vrp</c>), the family flag, and the detection fingerprints of
	/// the two platforms.
	/// </summary>
	[Fact]
	public void Core_NoLongerHoldsTheNamesThatMovedIntoThePackage()
	{
		// Act
		Type[] coreTypes = _core.GetTypes();
		Type? detection = _core.GetType("GoldBull.NetTiller.Core.Detection.PlatformDetection");
		Type? family = _core.GetType("GoldBull.NetTiller.Core.Configuration.ConfigFamily");

		// Assert
		Assert.DoesNotContain(coreTypes, static type => type.Name is "HuaweiDriver" or "HuaweiVrpv8Driver" or "HuaweiDriverLogin" or "HuaweiPlatform" or "HuaweiVrpv8Platform" or "HuaweiPortStateProfile");
		Assert.Null(typeof(ConfigFamilyId).GetField("Vrp", ANY_STATIC));
		Assert.Null(typeof(ConfigFamilyId).GetProperty("Vrp", ANY_STATIC));
		Assert.Empty(detection?.GetMember("Huawei", ANY_STATIC) ?? []);
		Assert.Empty(detection?.GetMember("HuaweiVrpv8", ANY_STATIC) ?? []);
		Assert.NotNull(family);
		Assert.DoesNotContain("Vrp", Enum.GetNames(family));
	}

	/// <summary>
	/// Verifies that the package has no log method: no method of any type of the assembly carries the attribute of a source-generated log message, so the package owns no block of event ids and writes no log entry. A log site added later must reserve a block of ids first
	/// and replace this test.
	/// </summary>
	[Fact]
	public void Package_HasNoLoggerMessageMethod()
	{
		// Act
		MethodInfo[] logMethods =
		[
			.. _package.GetTypes()
				.SelectMany(static type => type.GetMethods(DECLARED | BindingFlags.Public | BindingFlags.NonPublic))
				.Where(static method => method.GetCustomAttributesData().Any(static data => data.AttributeType.Name.EndsWith("LoggerMessageAttribute", StringComparison.Ordinal))),
		];

		// Assert
		Assert.Empty(logMethods);
	}

	/// <summary>
	/// Verifies that the package has no source-generated log class and refers to no assembly of the logging library of the repository: no type or method of the assembly is marked as generated by a logging generator, and no assembly whose name starts with <c>GoldBull.Logging</c> is
	/// referenced, so the package neither defines nor uses a log block (the abstractions of Microsoft.Extensions.Logging are referenced because the logger type is part of the signatures of the core, and are not judged here).
	/// </summary>
	[Fact]
	public void Package_HasNoSourceGeneratedLogClassAndReferencesNoLoggingAssembly()
	{
		// Act
		string[] generatedByLogging =
		[
			.. _package.GetTypes()
				.SelectMany(static type => ((MemberInfo[])[type]).Concat(type.GetMethods(DECLARED | BindingFlags.Public | BindingFlags.NonPublic)))
				.SelectMany(static member => member.GetCustomAttributesData())
				.Where(static data => data.AttributeType.Name == "GeneratedCodeAttribute")
				.Select(static data => data.ConstructorArguments.Count > 0 ? data.ConstructorArguments[0].Value?.ToString() ?? string.Empty : string.Empty)
				.Where(static tool => tool.Contains("Logging", StringComparison.OrdinalIgnoreCase) || tool.Contains("LoggerMessage", StringComparison.OrdinalIgnoreCase)),
		];
		string[] loggingReferences = [.. _package.GetReferencedAssemblies().Select(static reference => reference.Name ?? string.Empty).Where(static name => name.StartsWith("GoldBull.Logging", StringComparison.Ordinal))];

		// Assert
		Assert.Empty(generatedByLogging);
		Assert.Empty(loggingReferences);
		Assert.DoesNotContain(_package.GetTypes(), static type => type.Name.Contains("LogBlock", StringComparison.Ordinal) || type.Name.StartsWith("LogExtensions", StringComparison.Ordinal));
	}
}
