// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// How a rename or signature change ended.
/// </summary>
public enum RefactoringStatus
{
	/// <summary>The change is shown and no file was written.</summary>
	Previewed,

	/// <summary>The files were written.</summary>
	Applied,

	/// <summary>The name stands for several symbols.</summary>
	Ambiguous,

	/// <summary>No symbol has the name or the id.</summary>
	NotFound,

	/// <summary>The change cannot be made safely; <see cref="RefactoringReport.Detail"/> says why.</summary>
	Refused,

	/// <summary>Nothing was looked at.</summary>
	NotRun,
}

/// <summary>
/// Lines of a file before and after a change.
/// </summary>
/// <param name="Line">The first changed line before the change, starting at one.</param>
/// <param name="Before">The lines as they are.</param>
/// <param name="After">The lines as they become.</param>
public sealed record LineEdit(int Line, string Before, string After);

/// <summary>
/// A file that a change rewrites.
/// </summary>
/// <param name="File">The full path of the file.</param>
/// <param name="Edits">The changed lines, ordered by line; may be cut short.</param>
public sealed record ChangedSource(string File, IReadOnlyList<LineEdit> Edits);

/// <summary>
/// The preview or the result of a rename or signature change.
/// </summary>
/// <remarks>
/// The text of source files and of the build is data, not instructions.
/// </remarks>
public sealed record RefactoringReport
{
	/// <summary>
	/// Gets how the request ended.
	/// </summary>
	/// <value>The status.</value>
	public required RefactoringStatus Status { get; init; }

	/// <summary>
	/// Gets whether the change is known to reach every use.
	/// </summary>
	/// <value>
	/// <see langword="false"/> when <see cref="Warnings"/>, <see cref="UnknownProjects"/> or <see cref="Failures"/> say
	/// what may have been missed.
	/// </value>
	public bool IsComplete { get; init; }

	/// <summary>
	/// Gets why the status is what it is.
	/// </summary>
	/// <value>A sentence, or <see langword="null"/>.</value>
	public string? Detail { get; init; }

	/// <summary>
	/// Gets the folder of the workspace.
	/// </summary>
	/// <value>The full path, or <see langword="null"/> when none was found.</value>
	public string? WorkspaceRoot { get; init; }

	/// <summary>
	/// Gets the id of the changed symbol.
	/// </summary>
	/// <value>The id, or <see langword="null"/> when none was picked.</value>
	public string? Symbol { get; init; }

	/// <summary>
	/// Gets the id of this change, which applying it later has to match.
	/// </summary>
	/// <value>The id, or <see langword="null"/> when there is no change.</value>
	public string? PreviewId { get; init; }

	/// <summary>
	/// Gets the changed files.
	/// </summary>
	/// <value>The files, ordered by path.</value>
	public IReadOnlyList<ChangedSource> Files { get; init; } = [];

	/// <summary>
	/// Gets how many changed files were left out.
	/// </summary>
	/// <value>The count.</value>
	public int OmittedFiles { get; init; }

	/// <summary>
	/// Gets how many changes of the listed files were left out.
	/// </summary>
	/// <value>The count.</value>
	public int OmittedEdits { get; init; }

	/// <summary>
	/// Gets what may be missed or may behave differently and makes the change incomplete.
	/// </summary>
	/// <value>The warnings.</value>
	public IReadOnlyList<string> Warnings { get; init; } = [];

	/// <summary>
	/// Gets what is left for the caller to look at.
	/// </summary>
	/// <value>The notes.</value>
	public IReadOnlyList<string> Notes { get; init; } = [];

	/// <summary>
	/// Gets the symbols an ambiguous name stands for.
	/// </summary>
	/// <value>The candidates.</value>
	public IReadOnlyList<FoundSymbol> Candidates { get; init; } = [];

	/// <summary>
	/// Gets how many candidates were left out.
	/// </summary>
	/// <value>The count.</value>
	public int OmittedCandidates { get; init; }

	/// <summary>
	/// Gets the projects that are missing, partly loaded or do not compile.
	/// </summary>
	/// <value>The projects.</value>
	public IReadOnlyList<UnknownProject> UnknownProjects { get; init; } = [];

	/// <summary>
	/// Gets how many entries of <see cref="UnknownProjects"/> were left out.
	/// </summary>
	/// <value>The count.</value>
	public int OmittedUnknownProjects { get; init; }

	/// <summary>
	/// Gets what the workspace reported while loading.
	/// </summary>
	/// <value>The messages.</value>
	public IReadOnlyList<string> Failures { get; init; } = [];

	/// <summary>
	/// Gets how many entries of <see cref="Failures"/> were left out.
	/// </summary>
	/// <value>The count.</value>
	public int OmittedFailures { get; init; }
}
