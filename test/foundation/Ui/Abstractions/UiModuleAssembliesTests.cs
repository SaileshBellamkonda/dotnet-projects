// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Covers which assemblies <see cref="UiModuleAssemblies"/> hands to a router.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class UiModuleAssembliesTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetAdditional_ListsEachAssemblyOnceAndLeavesOutTheApplications()
	{
		Assembly application = typeof(UiModuleAssembliesTests).Assembly;
		Assembly library = typeof(UiModule).Assembly;
		Assembly other = typeof(string).Assembly;
		UiModule[] modules =
		[
			new("pages", application),
			new("first", library),
			new("second", library),
			new("third", other),
		];

		IReadOnlyList<Assembly> additional = UiModuleAssemblies.GetAdditional(modules, application);

		Assert.Equal([library, other], additional);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetAdditional_WithoutModules_IsEmpty()
	{
		IReadOnlyList<Assembly> additional = UiModuleAssemblies.GetAdditional([], typeof(UiModuleAssembliesTests).Assembly);

		Assert.Empty(additional);
	}
}
