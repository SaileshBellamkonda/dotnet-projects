// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Selection;

/// <summary>
/// Decides whether an evaluated project is a test project.
/// </summary>
public static class TestProjectRule
{
	/// <summary>
	/// Determines whether the property values of a project mark it as a test project.
	/// </summary>
	/// <param name="isTestProject">The evaluated <c>IsTestProject</c> property.</param>
	/// <param name="isTestingPlatformApplication">The evaluated <c>IsTestingPlatformApplication</c> property.</param>
	/// <returns><see langword="true"/> when either value is <c>true</c>, in any casing; otherwise <see langword="false"/>.</returns>
	public static bool IsTestProject(string? isTestProject, string? isTestingPlatformApplication) =>
		string.Equals(isTestProject, bool.TrueString, StringComparison.OrdinalIgnoreCase)
		|| string.Equals(isTestingPlatformApplication, bool.TrueString, StringComparison.OrdinalIgnoreCase);
}
