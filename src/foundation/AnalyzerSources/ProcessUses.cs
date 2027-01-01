// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AnalyzerSources;

/// <summary>
/// The member uses that start or reach a process.
/// </summary>
internal static class ProcessUses
{
	/// <summary>
	/// Says whether a use starts or reaches a process.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	public static bool Matches(MemberUse use) => use.IsOnDerived("System.Diagnostics", "Process");
}
