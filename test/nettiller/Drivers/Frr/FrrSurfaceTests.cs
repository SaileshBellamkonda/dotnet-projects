// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Drivers.Frr;

/// <summary>
/// Tests of what the Frr package shows to other assemblies: its one verb class and nothing else, with the driver and the platform data kept internal, what the package refers to, what the core grants the package tests (nothing), the names that the core no longer holds because they
/// moved into the package, and the fact that the package has no log block and no log method.
/// </summary>
/// <remarks>
/// The pins are literal on purpose: widening the surface later is not a breaking change while narrowing it is. The package logs nothing, so a log method added later must reserve a block of event ids first; the tests of the absence fail on the first such method.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FrrSurfaceTests
{
	private const string NAMESPACE = "GoldBull.NetTiller.Drivers.Frr.";

	private const BindingFlags DECLARED = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private const BindingFlags ANY_STATIC = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

	private static readonly Assembly _package = typeof(FrrDriverExtensions).Assembly;

	private static readonly Assembly _core = typeof(DeviceDriver).Assembly;

	/// <summary>
	/// Verifies that the driver class stays internal and sealed, and derives from the driver base class of the core: it is reached through the registry by the key of its platform, never by its type.
	/// </summary>
	[Fact]
	public void Driver_OfThePackage_IsNotVisibleSealedAndADeviceDriver()
	{
		// Act
		Type? type = _package.GetType(NAMESPACE + "FrrDriver");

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
		Type type = typeof(FrrDriver);

		// Act
		MemberInfo[] members = [.. type.GetMembers(DECLARED)];

		// Assert
		ConstructorInfo constructor = Assert.IsAssignableFrom<ConstructorInfo>(Assert.Single(members));
		Assert.True(constructor.IsPublic);
		Assert.Empty(constructor.GetParameters());
	}

	/// <summary>
	/// Verifies that the data classes of the package stay internal and static: the platform description and the port-state profile are the business of the package and of the tests it grants.
	/// </summary>
	/// <param name="name">The simple name of the type.</param>
	[Theory]
	[InlineData("FrrPlatform")]
	[InlineData("FrrPortStateProfile")]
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
	/// Verifies that the package exports exactly its one verb class.
	/// </summary>
	[Fact]
	public void Package_Exports_ExactlyTheVerbClass()
	{
		// Act
		string[] exported = [.. _package.GetExportedTypes().Select(static type => type.FullName ?? type.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["GoldBull.NetTiller.Drivers.Frr.FrrDriverExtensions"], exported);
	}

	/// <summary>
	/// Verifies that the verb class is a public static class (abstract and sealed in the metadata), so that its verbs are extension methods and no instance of it exists.
	/// </summary>
	[Fact]
	public void VerbClass_OfThePackage_IsPublicStatic()
	{
		// Act
		Type type = typeof(FrrDriverExtensions);

		// Assert
		Assert.True(type.IsPublic);
		Assert.True(type.IsAbstract && type.IsSealed);
	}

	/// <summary>
	/// Verifies that the public verbs of the package are exactly the two verbs of the drivers scope, each an extension method on the scope that takes it and returns it: the package has no update verb, no options class and no verb of the templates scope, so a verb added or lost is a
	/// deliberate change of this test.
	/// </summary>
	[Fact]
	public void Verbs_OfThePackage_AreTheTwoDriverVerbs()
	{
		// Act
		MethodInfo[] methods = [.. _package.GetExportedTypes().SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))];
		string[] verbs = [.. methods.Select(static method => method.DeclaringType!.Name + "." + method.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["FrrDriverExtensions.AddFrrDriver", "FrrDriverExtensions.RemoveFrrDriver"], verbs);
		Assert.All(methods, static method =>
		{
			Assert.True(method.IsDefined(typeof(ExtensionAttribute), inherit: false));
			Assert.Equal(typeof(IDriversBuilder), method.ReturnType);
			ParameterInfo parameter = Assert.Single(method.GetParameters());
			Assert.Equal(typeof(IDriversBuilder), parameter.ParameterType);
			Assert.Equal("drivers", parameter.Name);
		});
	}

	/// <summary>
	/// Verifies that the package has no public constant, no public field and no public property: the owner and the group are internal.
	/// </summary>
	[Fact]
	public void PublicFieldsAndProperties_OfThePackage_AreNone()
	{
		// Act
		FieldInfo[] fields = [.. _package.GetExportedTypes().SelectMany(static type => type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))];
		PropertyInfo[] properties = [.. _package.GetExportedTypes().SelectMany(static type => type.GetProperties(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))];

		// Assert
		Assert.Empty(fields);
		Assert.Empty(properties);
	}

	/// <summary>
	/// Verifies that the package refers to no NetTiller assembly but NetTiller.Core and NetTiller.Profiles: a vendor package reaches its product through the core and the profiles package only. The foundation assemblies that the compiler adds because the core hands on their types
	/// are not judged here.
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
		Assert.DoesNotContain(grants, static grant => grant.Contains("Drivers.Frr", StringComparison.Ordinal));
		Assert.DoesNotContain(grants, static grant => grant.Contains("Frr", StringComparison.Ordinal));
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
		Assert.Equal(["GoldBull.NetTiller.Drivers.Frr.Tests"], grants);
	}

	/// <summary>
	/// Verifies that the core and the profiles package no longer hold what moved into the package: the driver, the platform description and the port-state profile, the group constant of the driver, and the detection fingerprints of the platform.
	/// </summary>
	[Fact]
	public void Core_NoLongerHoldsTheNamesThatMovedIntoThePackage()
	{
		// Act
		Type[] coreTypes = _core.GetTypes();
		Type[] profileTypes = typeof(PortStateProfile).Assembly.GetTypes();
		Type? detection = _core.GetType("GoldBull.NetTiller.Core.Detection.PlatformDetection");

		// Assert
		Assert.DoesNotContain(coreTypes, static type => type.Name is "FrrDriver" or "FrrPlatform" or "FrrPortStateProfile");
		Assert.DoesNotContain(profileTypes, static type => type.Name is "FrrPortStateProfile" or "FrrDriver");
		Assert.DoesNotContain(coreTypes.SelectMany(static type => type.GetFields(ANY_STATIC)), static field => field.Name == "FRR_GROUP");
		Assert.Empty(detection?.GetMember("Frr", ANY_STATIC) ?? []);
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
