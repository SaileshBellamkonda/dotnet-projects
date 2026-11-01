// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of what the Linux package shows to other assemblies: its two verb classes and the options class of the update verb and nothing else, with the driver, the platform data and the command set of the file transfer kept internal, what the package refers to, what the core
/// grants the package tests (nothing), the names that the core no longer holds because they moved into the package, and the fact that the package has no log block and no log method.
/// </summary>
/// <remarks>
/// The pins are literal on purpose: widening the surface later is not a breaking change while narrowing it is. The package logs nothing, so a log method added later must reserve a block of event ids first; the tests of the absence fail on the first such method.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxSurfaceTests
{
	private const string NAMESPACE = "GoldBull.NetTiller.Drivers.Linux.";

	private const BindingFlags DECLARED = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private const BindingFlags ANY_STATIC = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

	private static readonly Assembly _package = typeof(LinuxDriverExtensions).Assembly;

	private static readonly Assembly _core = typeof(DeviceDriver).Assembly;

	/// <summary>
	/// Verifies that the driver class stays internal and sealed, and derives from the driver base class of the core: it is reached through the registry by the key of its platform, never by its type.
	/// </summary>
	[Fact]
	public void Driver_OfThePackage_IsNotVisibleSealedAndADeviceDriver()
	{
		// Act
		Type? type = _package.GetType(NAMESPACE + "LinuxDriver");

		// Assert
		Assert.NotNull(type);
		Assert.False(type.IsVisible);
		Assert.DoesNotContain(type, _package.GetExportedTypes());
		Assert.True(type.IsSealed);
		Assert.False(type.IsAbstract);
		Assert.Equal(typeof(DeviceDriver), type.BaseType);
	}

	/// <summary>
	/// Verifies that the data classes of the package stay internal: the platform description, the port-state profile and the command set of the file transfer are the business of the package and of the tests it grants.
	/// </summary>
	/// <param name="name">The simple name of the type.</param>
	[Theory]
	[InlineData("LinuxPlatform")]
	[InlineData("LinuxPortStateProfile")]
	[InlineData("LinuxFileTransferCommandSet")]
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
	/// Verifies that the command set is a sealed class that derives from the command-set base class of the core, which is public because a host may add a command set of its own.
	/// </summary>
	[Fact]
	public void CommandSet_OfThePackage_IsSealedAndDerivesFromTheBaseClassOfTheCore()
	{
		// Act
		Type? type = _package.GetType(NAMESPACE + "LinuxFileTransferCommandSet");

		// Assert
		Assert.NotNull(type);
		Assert.True(type.IsSealed);
		Assert.Equal(typeof(FileTransferCommandSet), type.BaseType);
		Assert.True(typeof(FileTransferCommandSet).IsPublic);
	}

	/// <summary>
	/// Verifies that the package exports exactly its two verb classes and the options class of the update verb.
	/// </summary>
	[Fact]
	public void Package_Exports_ExactlyTheTwoVerbClassesAndTheOptions()
	{
		// Act
		string[] exported = [.. _package.GetExportedTypes().Select(static type => type.FullName ?? type.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"GoldBull.NetTiller.Drivers.Linux.LinuxDriverExtensions",
				"GoldBull.NetTiller.Drivers.Linux.LinuxDriverOptions",
				"GoldBull.NetTiller.Drivers.Linux.LinuxTemplateExtensions",
			],
			exported);
	}

	/// <summary>
	/// Verifies that each verb class is a public static class (abstract and sealed in the metadata), so that its verbs are extension methods and no instance of it exists.
	/// </summary>
	/// <param name="name">The full name of the verb class.</param>
	[Theory]
	[InlineData("GoldBull.NetTiller.Drivers.Linux.LinuxDriverExtensions")]
	[InlineData("GoldBull.NetTiller.Drivers.Linux.LinuxTemplateExtensions")]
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
	/// Verifies that the options class is public, sealed and not static, and that its public members are the command setting and the Enter sequence setting, each with a getter and a setter.
	/// </summary>
	[Fact]
	public void Options_OfTheUpdateVerb_IsAPublicSealedClassWithTheCommandAndTheEnterSequence()
	{
		// Act
		Type options = typeof(LinuxDriverOptions);
		PropertyInfo[] properties = [.. options.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)];
		MethodInfo[] methods = [.. options.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(static method => !method.IsSpecialName)];

		// Assert
		Assert.True(options.IsPublic);
		Assert.True(options.IsSealed);
		Assert.False(options.IsAbstract);
		Assert.Equal(["EnterSequence", "RunningConfigCommand"], properties.Select(static property => property.Name).Order(StringComparer.Ordinal));
		Assert.All(properties, static setting =>
		{
			Assert.Equal(typeof(string), setting.PropertyType);
			Assert.True(setting.CanRead && setting.CanWrite);
		});
		Assert.Empty(methods);
	}

	/// <summary>
	/// Verifies that the public verbs of the package are exactly the three verbs of the drivers scope and the four verbs of the templates scope, each an extension method on its scope, so a verb added or lost is a deliberate change of this test.
	/// </summary>
	[Fact]
	public void Verbs_OfThePackage_AreTheThreeDriverVerbsAndTheFourTemplateVerbs()
	{
		// Act
		string[] verbs = [.. _package.GetExportedTypes().SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)).Select(static method => method.DeclaringType!.Name + "." + method.Name).Order(StringComparer.Ordinal)];
		MethodInfo[] methods = [.. _package.GetExportedTypes().SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))];

		// Assert
		Assert.Equal(
			[
				"LinuxDriverExtensions.AddLinuxDriver",
				"LinuxDriverExtensions.RemoveLinuxDriver",
				"LinuxDriverExtensions.UpdateLinuxDriver",
				"LinuxTemplateExtensions.AddLinuxTemplates",
				"LinuxTemplateExtensions.RemoveLinuxTemplate",
				"LinuxTemplateExtensions.RemoveLinuxTemplates",
				"LinuxTemplateExtensions.UpdateLinuxTemplate",
			],
			verbs);
		Assert.All(methods, static method => Assert.True(method.IsDefined(typeof(ExtensionAttribute), inherit: false)));
		Assert.Equal(3, methods.Count(static method => method.GetParameters()[0].ParameterType == typeof(IDriversBuilder)));
		Assert.Equal(4, methods.Count(static method => method.GetParameters()[0].ParameterType == typeof(ITemplatesBuilder)));
	}

	/// <summary>
	/// Verifies that the public constant of the package is the id of the template pack and nothing else: the owner, the group and the other constants are internal.
	/// </summary>
	[Fact]
	public void PublicConstants_OfThePackage_AreThePackIdOnly()
	{
		// Act
		string[] constants =
		[
			.. _package.GetExportedTypes()
				.SelectMany(static type => type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
				.Select(static field => field.DeclaringType!.Name + "." + field.Name + "=" + field.GetRawConstantValue())
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(["LinuxTemplateExtensions.PACK_ID=linux-templates"], constants);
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
		Assert.DoesNotContain(grants, static grant => grant.Contains("Drivers.Linux", StringComparison.Ordinal));
		Assert.DoesNotContain(grants, static grant => grant.Contains("Linux", StringComparison.Ordinal));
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
		Assert.Equal(["GoldBull.NetTiller.Drivers.Linux.Tests"], grants);
	}

	/// <summary>
	/// Verifies that the core and the profiles package no longer hold what moved into the package: the driver, the platform description, the command set of the file transfer (and its partial) and the port-state profile, and the detection fingerprint of the platform.
	/// </summary>
	[Fact]
	public void Core_NoLongerHoldsTheNamesThatMovedIntoThePackage()
	{
		// Act
		Type[] coreTypes = _core.GetTypes();
		Type[] profileTypes = typeof(PortStateProfile).Assembly.GetTypes();
		Type? detection = _core.GetType("GoldBull.NetTiller.Core.Detection.PlatformDetection");

		// Assert
		Assert.DoesNotContain(coreTypes, static type => type.Name is "LinuxDriver" or "LinuxPlatform" or "LinuxFileTransferCommandSet" or "LinuxPortStateProfile");
		Assert.DoesNotContain(profileTypes, static type => type.Name is "LinuxPortStateProfile" or "LinuxDriver");
		Assert.Empty(detection?.GetMember("Linux", ANY_STATIC) ?? []);
	}

	/// <summary>
	/// Verifies that the package has no log method: no method of any type of the assembly carries the attribute of a source-generated log message, so the package owns no block of event ids and writes no log entry. A log site added later must reserve a block of ids first and replace this test.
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
	/// referenced, so the package neither defines nor uses a log block.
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
