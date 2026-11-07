// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// Tests of what the Vyos package shows to other assemblies: its two verb classes and nothing else, with the driver and the platform data kept internal, what the package refers to, what the core grants the package tests (nothing), the names that the core and the profiles
/// package no longer hold because they moved into the package, and the fact that the package has no log block and no log method.
/// </summary>
/// <remarks>
/// The pins are literal on purpose: widening the surface later is not a breaking change while narrowing it is. The package logs nothing, so a log method added later must reserve a block of event ids first; the tests of the absence fail on the first such method.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosSurfaceTests
{
	private const string NAMESPACE = "GoldBull.NetTiller.Drivers.Vyos.";

	private const BindingFlags DECLARED = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private const BindingFlags ANY_STATIC = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

	private static readonly Assembly _package = typeof(VyosDriverExtensions).Assembly;

	private static readonly Assembly _core = typeof(DeviceDriver).Assembly;

	/// <summary>
	/// Verifies that the driver class stays internal and sealed, and derives from the driver base class of the core: it is reached through the registry by the key of its platform, never by its type.
	/// </summary>
	[Fact]
	public void Driver_OfThePackage_IsNotVisibleSealedAndADeviceDriver()
	{
		// Act
		Type? type = _package.GetType(NAMESPACE + "VyosDriver");

		// Assert
		Assert.NotNull(type);
		Assert.False(type.IsVisible);
		Assert.DoesNotContain(type, _package.GetExportedTypes());
		Assert.True(type.IsSealed);
		Assert.False(type.IsAbstract);
		Assert.Equal(typeof(DeviceDriver), type.BaseType);
	}

	/// <summary>
	/// Verifies that the driver adds nothing to the driver base class of the core: it declares one constructor and no other member, because the whole platform is described by data that the constructor passes on.
	/// </summary>
	[Fact]
	public void Driver_OfThePackage_DeclaresOnlyItsConstructor()
	{
		// Arrange
		Type type = typeof(VyosDriver);

		// Act
		MemberInfo[] members = [.. type.GetMembers(DECLARED)];

		// Assert
		ConstructorInfo constructor = Assert.IsAssignableFrom<ConstructorInfo>(Assert.Single(members));
		Assert.True(constructor.IsPublic);
		Assert.Empty(constructor.GetParameters());
	}

	/// <summary>
	/// Verifies that the data classes of the package stay internal and static: the platform description, the port-state profile and the config family switches are the business of the package and of the tests it grants.
	/// </summary>
	/// <param name="name">The simple name of the type.</param>
	[Theory]
	[InlineData("VyosPlatform")]
	[InlineData("VyosPortStateProfile")]
	[InlineData("VyosConfigData")]
	public void DataClasses_OfThePackage_AreNotVisibleAndStatic(string name)
	{
		// Act
		Type? type = _package.GetType(NAMESPACE + name);

		// Assert
		Assert.NotNull(type);
		Assert.False(type.IsVisible);
		Assert.DoesNotContain(type, _package.GetExportedTypes());
		Assert.True(type.IsAbstract && type.IsSealed);
	}

	/// <summary>
	/// Verifies that the package exports exactly its two verb classes.
	/// </summary>
	[Fact]
	public void Package_Exports_ExactlyTheTwoVerbClasses()
	{
		// Act
		string[] exported = [.. _package.GetExportedTypes().Select(static type => type.FullName ?? type.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["GoldBull.NetTiller.Drivers.Vyos.VyosDriverExtensions", "GoldBull.NetTiller.Drivers.Vyos.VyosTemplateExtensions"], exported);
	}

	/// <summary>
	/// Verifies that each verb class is a public static class (abstract and sealed in the metadata), so that its verbs are extension methods and no instance of it exists.
	/// </summary>
	/// <param name="name">The full name of the verb class.</param>
	[Theory]
	[InlineData("GoldBull.NetTiller.Drivers.Vyos.VyosDriverExtensions")]
	[InlineData("GoldBull.NetTiller.Drivers.Vyos.VyosTemplateExtensions")]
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
	/// Verifies that the public verbs of the package are exactly the two verbs of the drivers scope and the four verbs of the templates scope, each an extension method on its scope that takes it and returns it: the package has no update verb for the driver and no options class, so a
	/// verb added or lost is a deliberate change of this test.
	/// </summary>
	[Fact]
	public void Verbs_OfThePackage_AreTheTwoDriverVerbsAndTheFourTemplateVerbs()
	{
		// Act
		MethodInfo[] methods = [.. _package.GetExportedTypes().SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))];
		string[] verbs = [.. methods.Select(static method => method.DeclaringType!.Name + "." + method.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"VyosDriverExtensions.AddVyosDriver",
				"VyosDriverExtensions.RemoveVyosDriver",
				"VyosTemplateExtensions.AddVyosTemplates",
				"VyosTemplateExtensions.RemoveVyosTemplate",
				"VyosTemplateExtensions.RemoveVyosTemplates",
				"VyosTemplateExtensions.UpdateVyosTemplate",
			],
			verbs);
		Assert.All(methods, static method => Assert.True(method.IsDefined(typeof(ExtensionAttribute), inherit: false)));
		Assert.Equal(2, methods.Count(static method => method.GetParameters()[0].ParameterType == typeof(IDriversBuilder)));
		Assert.Equal(4, methods.Count(static method => method.GetParameters()[0].ParameterType == typeof(ITemplatesBuilder)));
		Assert.All(methods, static method => Assert.Equal(method.GetParameters()[0].ParameterType, method.ReturnType));
	}

	/// <summary>
	/// Verifies that the public constant of the package is the id of the template pack and nothing else: the owner, the group and the other constants are internal, and the package has no public field other than that constant and no public property.
	/// </summary>
	[Fact]
	public void PublicFieldsAndProperties_OfThePackage_AreThePackIdOnly()
	{
		// Act
		string[] constants =
		[
			.. _package.GetExportedTypes()
				.SelectMany(static type => type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
				.Select(static field => field.DeclaringType!.Name + "." + field.Name + "=" + field.GetRawConstantValue())
				.Order(StringComparer.Ordinal),
		];
		PropertyInfo[] properties = [.. _package.GetExportedTypes().SelectMany(static type => type.GetProperties(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))];

		// Assert
		Assert.Equal(["VyosTemplateExtensions.PACK_ID=vyos-templates"], constants);
		Assert.Empty(properties);
	}

	/// <summary>
	/// Verifies that the package refers to no NetTiller assembly but NetTiller.Core and NetTiller.Profiles: a vendor package reaches its product through the core and the profiles package only, and has no reference to a template engine. The foundation assemblies that the compiler
	/// adds because the core hands on their types are not judged here.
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
		Assert.DoesNotContain(grants, static grant => grant.Contains("Drivers.Vyos", StringComparison.Ordinal));
		Assert.DoesNotContain(grants, static grant => grant.Contains("Vyos", StringComparison.Ordinal));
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
		Assert.Equal(["GoldBull.NetTiller.Drivers.Vyos.Tests"], grants);
	}

	/// <summary>
	/// Verifies that the core and the profiles package hold none of what belongs to the package: the driver, the platform description and the port-state profile, the group constant of the driver, the fingerprints of the platform, the family of the platform in the public family
	/// identifiers and in the internal flags, and the three flag-list patterns that belong to the platform alone.
	/// </summary>
	[Fact]
	public void Core_NoLongerHoldsTheNamesThatMovedIntoThePackage()
	{
		// Act
		Type[] coreTypes = _core.GetTypes();
		Type[] profileTypes = typeof(PortStateProfile).Assembly.GetTypes();
		Type? detection = _core.GetType("GoldBull.NetTiller.Core.Detection.PlatformDetection");
		Type? flags = _core.GetType("GoldBull.NetTiller.Core.Configuration.ConfigFamily");
		Type? patterns = Array.Find(profileTypes, static type => type.Name == "PortStatePatterns");

		// Assert
		Assert.DoesNotContain(coreTypes, static type => type.Name is "VyosDriver" or "VyosPlatform" or "VyosPortStateProfile");
		Assert.DoesNotContain(profileTypes, static type => type.Name is "VyosPortStateProfile" or "VyosDriver");
		Assert.DoesNotContain(coreTypes.SelectMany(static type => type.GetFields(ANY_STATIC)), static field => field.Name == "VYOS_GROUP");
		Assert.Empty(detection?.GetMember("Vyos", ANY_STATIC) ?? []);
		Assert.Null(typeof(ConfigFamilyId).GetField("VyOs", ANY_STATIC));
		Assert.NotNull(flags);
		Assert.DoesNotContain("VyOs", Enum.GetNames(flags));
		Assert.Empty(patterns?.GetMember("LinkAdminDown", ANY_STATIC) ?? []);
		Assert.Empty(patterns?.GetMember("LinkOperDown", ANY_STATIC) ?? []);
		Assert.Empty(patterns?.GetMember("LINK_OPER_UP", ANY_STATIC) ?? []);
	}

	/// <summary>
	/// Verifies that the package has no log method: no method of any type of the assembly carries the attribute of a source-generated log message, so the package owns no block of event ids and writes no log entry. A log site added later must reserve a block of ids first and
	/// replace this test.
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
	/// Verifies that the package has no source-generated log class and refers to no assembly of the logging library of the repository: no type or method of the assembly is marked as generated by a logging generator, and no assembly whose name starts with <c>GoldBull.Logging</c>
	/// is referenced, so the package neither defines nor uses a log block.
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
