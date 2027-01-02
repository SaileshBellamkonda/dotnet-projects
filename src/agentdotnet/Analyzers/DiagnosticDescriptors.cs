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

	/// <summary>
	/// GBAG202: a refinement struct is used as its default value.
	/// </summary>
	public static readonly DiagnosticDescriptor UnvalidatedDefault = Create(
		"GBAG202",
		"Unvalidated default value",
		"This is the default value of the refinement type '{0}', which its predicate never checked");

	/// <summary>
	/// GBAG203: an array is filled with default values of a refinement struct.
	/// </summary>
	public static readonly DiagnosticDescriptor UnvalidatedArray = Create(
		"GBAG203",
		"Array of unvalidated values",
		"The elements of this array are default values of the refinement type '{0}', which its predicate never checked");

	/// <summary>
	/// GBAG204: a refinement type is created without running a constructor.
	/// </summary>
	public static readonly DiagnosticDescriptor SkippedConstructor = Create(
		"GBAG204",
		"Skipped refinement constructor",
		"This creates '{0}' without running its constructor, so its predicate checks nothing");

	/// <summary>
	/// GBAG205: a constructor of a refinement type sets it up without the validating one.
	/// </summary>
	public static readonly DiagnosticDescriptor UnvalidatingConstructor = Create(
		"GBAG205",
		"Unvalidating refinement constructor",
		"This sets up '{0}' without its predicate: chain to the generated constructor with this(value) and do not assign Value");

	private static DiagnosticDescriptor Create(string id, string title, string messageFormat)
		=> new(id, title, messageFormat, CATEGORY, DiagnosticSeverity.Warning, isEnabledByDefault: true);
}
