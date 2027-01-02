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
	/// GBAG002: a line of an effect catalogue cannot be read.
	/// </summary>
	public static readonly DiagnosticDescriptor MalformedCatalogEntry = Create(
		"GBAG002",
		"Malformed effect catalogue entry",
		"Line {1} of '{0}' is not read: {2}");

	/// <summary>
	/// GBAG101: a task is neither awaited nor handed on.
	/// </summary>
	public static readonly DiagnosticDescriptor FireAndForget = Create(
		"GBAG101",
		"Fire-and-forget task",
		"This task is neither awaited nor handed on, so nothing observes its failure");

	/// <summary>
	/// GBAG102: a task scope can be used after its block.
	/// </summary>
	public static readonly DiagnosticDescriptor ScopeEscape = Create(
		"GBAG102",
		"Escaping task scope",
		"The task scope '{0}' can be used after the block that awaits its tasks");

	/// <summary>
	/// GBAG104: a task of a scope ignores the cancellation token.
	/// </summary>
	public static readonly DiagnosticDescriptor IgnoredScopeToken = Create(
		"GBAG104",
		"Ignored scope token",
		"This task does not use its cancellation token, so cancelling the scope does not reach it");

	/// <summary>
	/// GBAG103: declared ownership of a disposable value is dropped.
	/// </summary>
	public static readonly DiagnosticDescriptor DroppedOwnership = Create(
		"GBAG103",
		"Dropped ownership",
		"The ownership of {0} is dropped: it is not disposed, stored, returned or passed to a [TakesOwnership] parameter");

	private static DiagnosticDescriptor Create(string id, string title, string messageFormat)
		=> new(id, title, messageFormat, CATEGORY, DiagnosticSeverity.Warning, isEnabledByDefault: true);
}
