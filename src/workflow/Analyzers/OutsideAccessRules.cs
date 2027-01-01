// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// The rule about reaching outside the workflow: files, the network, databases, processes, the console and the
/// environment.
/// </summary>
internal static class OutsideAccessRules
{
	/// <summary>
	/// Finds the rule a member use breaks.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns>The rule, or <see langword="null"/> when none applies.</returns>
	public static DiagnosticDescriptor? Match(MemberUse use)
		=> FileSystemUses.Matches(use) || NetworkUses.Matches(use) || DatabaseUses.Matches(use) || ProcessUses.Matches(use) || HostEnvironmentUses.Matches(use)
			? DiagnosticDescriptors.OutsideAccess
			: null;
}
