// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Generators;

/// <summary>
/// The diagnostics the generator reports.
/// </summary>
internal static class DiagnosticDescriptors
{
	/// <summary>
	/// GBAG201: a type marked as a refinement cannot be completed.
	/// </summary>
	public static readonly DiagnosticDescriptor CannotGenerate = Create(
		"GBAG201",
		"Refinement type cannot be generated",
		"'{0}' gets no validating constructor: {1}");

	private static DiagnosticDescriptor Create(string id, string title, string messageFormat)
		=> new(id, title, messageFormat, "GoldBull.AgentDotNet", DiagnosticSeverity.Warning, isEnabledByDefault: true);
}
