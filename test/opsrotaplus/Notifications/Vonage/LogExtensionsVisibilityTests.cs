// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves the Vonage adapter keeps its source-generated log methods to itself: the type that holds them is not part
/// of the assembly's public surface, so a consumer referencing several adapters never sees duplicate type names.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class LogExtensionsVisibilityTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void LogExtensions_IsNotExportedFromTheAdapterAssembly()
	{
		Type[] exportedTypes = typeof(OpsRotaPlusVonageOptions).Assembly.GetExportedTypes();

		Assert.DoesNotContain(exportedTypes, type => type.Name == "LogExtensions");
	}
}
