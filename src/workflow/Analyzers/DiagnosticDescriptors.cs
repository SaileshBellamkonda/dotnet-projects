// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// The diagnostics the analyzer reports.
/// </summary>
internal static class DiagnosticDescriptors
{
	private const string CATEGORY = "GoldBull.Workflow";

	/// <summary>
	/// GBWF001: the current time is read.
	/// </summary>
	public static readonly DiagnosticDescriptor CurrentTime = Create(
		"GBWF001",
		"Current time read in workflow code",
		"'{0}' reads the current time, which differs on replay; use context.CurrentUtcDateTime");

	/// <summary>
	/// GBWF002: a new identifier is made.
	/// </summary>
	public static readonly DiagnosticDescriptor NewIdentifier = Create(
		"GBWF002",
		"New identifier made in workflow code",
		"'{0}' makes a different identifier on every replay; use context.NewGuid()");

	/// <summary>
	/// GBWF003: a random value is drawn.
	/// </summary>
	public static readonly DiagnosticDescriptor RandomValue = Create(
		"GBWF003",
		"Random value drawn in workflow code",
		"'{0}' draws values the history does not record; use context.NewGuid() or draw the value in a step");

	/// <summary>
	/// GBWF004: work is scheduled outside the workflow.
	/// </summary>
	public static readonly DiagnosticDescriptor OtherScheduler = Create(
		"GBWF004",
		"Work scheduled outside the workflow",
		"'{0}' runs work outside the workflow's replay; use context.CreateTimer or a step");

	/// <summary>
	/// GBWF005: an await drops the replay context.
	/// </summary>
	public static readonly DiagnosticDescriptor LeavesContext = Create(
		"GBWF005",
		"Await leaves the replay context",
		"'{0}' resumes outside the workflow's replay context; use ConfigureAwait(true)");

	/// <summary>
	/// GBWF006: a task is waited for without await.
	/// </summary>
	public static readonly DiagnosticDescriptor BlockingWait = Create(
		"GBWF006",
		"Blocking wait in workflow code",
		"'{0}' blocks the replay thread; await the task instead, also after Task.WhenAll");

	/// <summary>
	/// GBWF007: something outside the workflow is accessed.
	/// </summary>
	public static readonly DiagnosticDescriptor OutsideAccess = Create(
		"GBWF007",
		"Outside access in workflow code",
		"'{0}' reaches outside the workflow; do it in a step");

	/// <summary>
	/// GBWF008: static state is written, or read while it can change.
	/// </summary>
	public static readonly DiagnosticDescriptor StaticState = Create(
		"GBWF008",
		"Static state used in workflow code",
		"'{0}' is static state that can differ on replay; pass the value in as input or as a step result");

	/// <summary>
	/// GBWF009: a value that differs per process is read.
	/// </summary>
	public static readonly DiagnosticDescriptor ProcessValue = Create(
		"GBWF009",
		"Per-process value read in workflow code",
		"'{0}' differs from process to process; use context.HashAsync for a value that stays the same");

	private static DiagnosticDescriptor Create(string id, string title, string messageFormat)
		=> new(id, title, messageFormat, CATEGORY, DiagnosticSeverity.Warning, isEnabledByDefault: true);
}
