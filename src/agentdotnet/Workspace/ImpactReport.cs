// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// What became of a question about the impact of a symbol.
/// </summary>
public enum ImpactStatus
{
	/// <summary>One symbol was picked and its impact is listed.</summary>
	Listed,

	/// <summary>The name stands for several symbols; one of their ids has to be picked.</summary>
	Ambiguous,

	/// <summary>No symbol of the loaded solution has the name or the id.</summary>
	NotFound,

	/// <summary>The question could not be asked.</summary>
	NotRun,
}

/// <summary>
/// What to ask about.
/// </summary>
public sealed record ImpactRequest
{
	/// <summary>
	/// Gets the folder of the workspace.
	/// </summary>
	/// <value>The root; nothing outside it is listed.</value>
	public required string Root { get; init; }

	/// <summary>
	/// Gets the solution, solution filter or project to load.
	/// </summary>
	/// <value>A path inside <see cref="Root"/>.</value>
	public required string Solution { get; init; }

	/// <summary>
	/// Gets the name of the symbol.
	/// </summary>
	/// <value>A name as <see cref="SymbolSearch.FindAsync"/> takes it; not read when <see cref="Id"/> is set.</value>
	public required string Name { get; init; }

	/// <summary>
	/// Gets the id that picks the symbol.
	/// </summary>
	/// <value>A <see cref="FoundSymbol.Id"/>, or <see langword="null"/> to look the name up.</value>
	public string? Id { get; init; }

	/// <summary>
	/// Gets the build configuration the projects are loaded with.
	/// </summary>
	/// <value>The configuration; <c>Debug</c> unless set.</value>
	public string Configuration { get; init; } = "Debug";

	/// <summary>
	/// Gets the most entries of each list of the report.
	/// </summary>
	/// <value>A positive count; 20 unless set.</value>
	public int MaxResults { get; init; } = 20;
}

/// <summary>
/// The answer about the impact of a symbol, with every list capped.
/// </summary>
/// <remarks>
/// Uses by reflection or by name are not seen, so an empty list does not prove that nothing is affected. Failures and
/// reasons come from the build, so they are data.
/// </remarks>
public sealed record ImpactReport
{
	/// <summary>
	/// Gets what became of the question.
	/// </summary>
	/// <value>The status.</value>
	public required ImpactStatus Status { get; init; }

	/// <summary>
	/// Gets whether the solution was loaded and evaluated whole and the searched projects compile.
	/// </summary>
	/// <value><see langword="false"/> when the lists are partial, so that there may be more.</value>
	public bool IsComplete { get; init; }

	/// <summary>
	/// Gets what to know beyond the lists.
	/// </summary>
	/// <value>A message, or <see langword="null"/>.</value>
	public string? Detail { get; init; }

	/// <summary>
	/// Gets the root of the workspace.
	/// </summary>
	/// <value>The full path, or <see langword="null"/> when there is none.</value>
	public string? WorkspaceRoot { get; init; }

	/// <summary>
	/// Gets the id of the symbol the impact is about.
	/// </summary>
	/// <value>The id, or <see langword="null"/> when none was picked.</value>
	public string? Symbol { get; init; }

	/// <summary>
	/// Gets the symbols an ambiguous name stands for.
	/// </summary>
	/// <value>The candidates, ordered by id.</value>
	public IReadOnlyList<FoundSymbol> Candidates { get; init; } = [];

	/// <summary>
	/// Gets how many candidates were left out.
	/// </summary>
	/// <value>The count.</value>
	public int OmittedCandidates { get; init; }

	/// <summary>
	/// Gets the members that use the symbol.
	/// </summary>
	/// <value>The members, each with its first uses.</value>
	public IReadOnlyList<ReferencingMember> Members { get; init; } = [];

	/// <summary>
	/// Gets how many members were left out.
	/// </summary>
	/// <value>The count.</value>
	public int OmittedMembers { get; init; }

	/// <summary>
	/// Gets the projects that declare or use the symbol.
	/// </summary>
	/// <value>The full paths.</value>
	public IReadOnlyList<string> Projects { get; init; } = [];

	/// <summary>
	/// Gets how many projects were left out.
	/// </summary>
	/// <value>The count.</value>
	public int OmittedProjects { get; init; }

	/// <summary>
	/// Gets the test projects that reach the symbol.
	/// </summary>
	/// <value>The test projects with a reason each.</value>
	public IReadOnlyList<ReachingTestProject> TestProjects { get; init; } = [];

	/// <summary>
	/// Gets how many test projects were left out.
	/// </summary>
	/// <value>The count.</value>
	public int OmittedTestProjects { get; init; }

	/// <summary>
	/// Gets the projects that are missing, only partly loaded or do not compile.
	/// </summary>
	/// <value>The projects, one entry for each reason.</value>
	public IReadOnlyList<UnknownProject> UnknownProjects { get; init; } = [];

	/// <summary>
	/// Gets how many entries of <see cref="UnknownProjects"/> were left out.
	/// </summary>
	/// <value>The count.</value>
	public int OmittedUnknownProjects { get; init; }

	/// <summary>
	/// Gets the failures reported while loading.
	/// </summary>
	/// <value>The messages.</value>
	public IReadOnlyList<string> Failures { get; init; } = [];

	/// <summary>
	/// Gets how many failures were left out.
	/// </summary>
	/// <value>The count.</value>
	public int OmittedFailures { get; init; }
}
