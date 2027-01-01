// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AnalyzerSources;

/// <summary>
/// The member uses that reach the console or the environment.
/// </summary>
internal static class HostEnvironmentUses
{
	/// <summary>
	/// Says whether a use reaches the console or the environment.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	// The new line string of the platform is the one member of Environment that reaches nothing.
	public static bool Matches(MemberUse use)
		=> use.IsOn("System", "Console") || (use.IsOn("System", "Environment") && use.Name != "NewLine");
}
