// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// Tests of what the Juniper package shows to other assemblies: its two verb classes and nothing else, with the driver, its options record, the option-based commit entry point and the three shell helpers of the driver kept internal.
/// </summary>
/// <remarks>
/// The pins are literal on purpose: widening the surface later is not a breaking change while narrowing it is.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JuniperSurfaceTests
{
	private const BindingFlags DECLARED = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private static readonly Assembly _package = typeof(JuniperDriverExtensions).Assembly;

	/// <summary>
	/// Verifies that the options record of the Junos commit stays internal: it is the way to a commit that the request of the session cannot carry, and it is not part of the surface of the package.
	/// </summary>
	[Fact]
	public void CommitOptions_OfThePackage_AreNotVisible()
	{
		// Act
		Type? type = _package.GetType("GoldBull.NetTiller.Drivers.Juniper.JuniperJunosCommitOptions");

		// Assert
		Assert.NotNull(type);
		Assert.False(type.IsVisible);
		Assert.DoesNotContain(type, _package.GetExportedTypes());
	}

	/// <summary>
	/// Verifies that the driver class stays internal: it is reached through the registry by the key of its platform, never by its type.
	/// </summary>
	[Fact]
	public void Driver_OfThePackage_IsNotVisible()
	{
		// Act
		Type? type = _package.GetType("GoldBull.NetTiller.Drivers.Juniper.JuniperJunosDriver");

		// Assert
		Assert.NotNull(type);
		Assert.False(type.IsVisible);
		Assert.DoesNotContain(type, _package.GetExportedTypes());
	}

	/// <summary>
	/// Verifies that the commit entry point of the driver that takes the options and a session is neither public nor protected, so it is not a member that a driver in another assembly could reach or override.
	/// </summary>
	[Fact]
	public void OptionBasedCommitEntryPoint_OfTheDriver_IsNotPublicOrProtected()
	{
		// Arrange
		Type driver = Assert.IsAssignableFrom<Type>(_package.GetType("GoldBull.NetTiller.Drivers.Juniper.JuniperJunosDriver"));

		// Act
		MethodInfo[] declared = [.. driver.GetMethods(DECLARED).Where(static candidate => candidate.Name == "CommitAsync" && candidate.GetParameters().Any(static parameter => parameter.ParameterType == typeof(DeviceSession)))];

		// Assert
		Assert.NotEmpty(declared);
		Assert.All(declared, static candidate => Assert.False(candidate.IsPublic || candidate.IsFamily || candidate.IsFamilyOrAssembly));
	}

	/// <summary>
	/// Verifies that the three shell helpers of the driver, the one that reaches the CLI from a shell, the one that opens a shell and the one that leaves it, are neither public nor protected.
	/// </summary>
	/// <param name="method">The name of the helper.</param>
	[Theory]
	[InlineData("StartCliAsync")]
	[InlineData("OpenShellAsync")]
	[InlineData("CloseShellAsync")]
	public void ShellHelper_OfTheDriver_IsNotPublicOrProtected(string method)
	{
		// Arrange
		Type driver = Assert.IsAssignableFrom<Type>(_package.GetType("GoldBull.NetTiller.Drivers.Juniper.JuniperJunosDriver"));

		// Act
		MethodInfo[] declared = [.. driver.GetMethods(DECLARED).Where(candidate => candidate.Name == method && candidate.GetParameters().Any(static parameter => parameter.ParameterType == typeof(DeviceSession)))];

		// Assert
		Assert.NotEmpty(declared);
		Assert.All(declared, static candidate => Assert.False(candidate.IsPublic || candidate.IsFamily || candidate.IsFamilyOrAssembly));
	}

	/// <summary>
	/// Verifies that the package exports exactly its two verb classes (the one on the drivers scope and the one on the templates scope) and the options class of the update verb.
	/// </summary>
	[Fact]
	public void Package_Exports_ExactlyTheTwoVerbClassesAndTheOptions()
	{
		// Act
		string[] exported = [.. _package.GetExportedTypes().Select(static type => type.FullName ?? type.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"GoldBull.NetTiller.Drivers.Juniper.JuniperDriverExtensions",
				"GoldBull.NetTiller.Drivers.Juniper.JuniperDriverOptions",
				"GoldBull.NetTiller.Drivers.Juniper.JuniperTemplateExtensions",
			],
			exported);
	}
}
