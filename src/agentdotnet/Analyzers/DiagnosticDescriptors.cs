// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// The diagnostics the analyzers report.
/// </summary>
internal static class DiagnosticDescriptors
{
	private const string CATEGORY = "GoldBull.AgentDotNet";

	/// <summary>
	/// GBAG001: a member uses an effect that its declaration does not list.
	/// </summary>
	public static readonly DiagnosticDescriptor UndeclaredEffect = Create(
		"GBAG001",
		"Undeclared effect",
		"'{0}' has the effect {1}, which the declaration on '{2}' does not list");

	/// <summary>
	/// GBAG101: a task is neither awaited nor handed on.
	/// </summary>
	public static readonly DiagnosticDescriptor FireAndForget = Create(
		"GBAG101",
		"Fire-and-forget task",
		"This task is neither awaited nor handed on, so nothing observes its failure");

	private static DiagnosticDescriptor Create(string id, string title, string messageFormat)
		=> new(id, title, messageFormat, CATEGORY, DiagnosticSeverity.Warning, isEnabledByDefault: true);
}
