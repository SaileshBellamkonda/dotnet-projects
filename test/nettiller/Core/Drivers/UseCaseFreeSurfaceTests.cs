// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that the core stays free of the use cases that are built on it: the port-state profile is an extension that a package outside the core declares and reads, so no public type or member of the core
/// names it, and the driver shows its descriptor to the engine only.
/// </summary>
/// <remarks>
/// The registry answers the descriptor of a device type through <see cref="DeviceDriverRegistry.TryGetPlatform"/>, which is the one public read of the data of a platform; the property of the driver is
/// not a second, unmerged answer next to it.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UseCaseFreeSurfaceTests
{
	private const BindingFlags DECLARED = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	/// <summary>
	/// Verifies that the descriptor of a driver is internal: the engine reads it, and a caller outside the assembly reads the descriptor of a device type from the registry.
	/// </summary>
	[Fact]
	public void DeviceDriver_Platform_IsInternal()
	{
		// Act
		PropertyInfo? exposed = typeof(DeviceDriver).GetProperty(nameof(DeviceDriver.Platform), BindingFlags.Instance | BindingFlags.Public);
		PropertyInfo? hidden = typeof(DeviceDriver).GetProperty(nameof(DeviceDriver.Platform), BindingFlags.Instance | BindingFlags.NonPublic);

		// Assert
		Assert.Null(exposed);
		Assert.NotNull(hidden);
		Assert.True(hidden.GetMethod!.IsAssembly);
	}

	/// <summary>
	/// Verifies that the registry still answers the descriptor of a device type publicly, the one way a package outside the core reads the data of a platform.
	/// </summary>
	[Fact]
	public void DeviceDriverRegistry_TryGetPlatform_IsPublic()
	{
		// Act
		MethodInfo? method = typeof(DeviceDriverRegistry).GetMethod(nameof(DeviceDriverRegistry.TryGetPlatform), BindingFlags.Instance | BindingFlags.Public);

		// Assert
		Assert.NotNull(method);
	}

	/// <summary>
	/// Verifies that no public type of the core, and no member of one, is named for the port-state profile.
	/// </summary>
	[Fact]
	public void PublicSurfaceOfTheCore_NamesNoPortState()
	{
		// Act
		string[] offenders =
		[
			.. typeof(DeviceDriver).Assembly.GetExportedTypes()
				.SelectMany(static type => type.GetMembers(DECLARED).Select(member => type.Name + "." + member.Name).Prepend(type.Name))
				.Where(static name => name.Contains("PortState", StringComparison.Ordinal)),
		];

		// Assert
		Assert.Empty(offenders);
	}
}
