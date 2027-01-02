// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// What to change in which solution, and whether to write the change.
/// </summary>
/// <remarks>
/// A request that does not ask to apply writes no file.
/// </remarks>
public abstract record RefactoringRequest
{
	/// <summary>
	/// Gets the folder of the workspace; no file outside it is written.
	/// </summary>
	/// <value>The folder of the workspace.</value>
	public required string Root { get; init; }

	/// <summary>
	/// Gets the solution, solution filter or project to load.
	/// </summary>
	/// <value>A path, relative to <see cref="Root"/> or full.</value>
	public required string Solution { get; init; }

	/// <summary>
	/// Gets the name of the symbol to change.
	/// </summary>
	/// <value>A simple or qualified name, such as <c>Type.Member</c>.</value>
	public required string Name { get; init; }

	/// <summary>
	/// Gets the id that picks one symbol of an ambiguous name.
	/// </summary>
	/// <value>A <see cref="FoundSymbol.Id"/>, or <see langword="null"/> to look the name up.</value>
	public string? Id { get; init; }

	/// <summary>
	/// Gets the build configuration of the load.
	/// </summary>
	/// <value>The configuration; <c>Debug</c> by default.</value>
	public string Configuration { get; init; } = "Debug";

	/// <summary>
	/// Gets how many entries of each list to report.
	/// </summary>
	/// <value>The most entries; 20 by default.</value>
	public int MaxResults { get; init; } = 20;

	/// <summary>
	/// Gets whether the change is written to the files.
	/// </summary>
	/// <value><see langword="true"/> to write; <see langword="false"/>, the default, to preview.</value>
	public bool Apply { get; init; }

	/// <summary>
	/// Gets the id of the preview that the change to apply has to match.
	/// </summary>
	/// <value>A <see cref="RefactoringReport.PreviewId"/>, or <see langword="null"/> to apply whatever the change is now.</value>
	public string? ExpectedPreviewId { get; init; }
}

/// <summary>
/// A rename of a type or member.
/// </summary>
public sealed record RenameRequest : RefactoringRequest
{
	/// <summary>
	/// Gets the new name.
	/// </summary>
	/// <value>A C# identifier that is not a keyword.</value>
	public required string NewName { get; init; }
}

/// <summary>
/// A change of the parameters of a method.
/// </summary>
public sealed record SignatureRequest : RefactoringRequest
{
	/// <summary>
	/// Gets the parameters the method has afterwards, in order and separated by commas.
	/// </summary>
	/// <value>
	/// The name of a parameter keeps it; a parameter that is not named is removed; <c>Type name = value</c> adds one and
	/// passes <c>value</c> at every call. An empty text removes every parameter.
	/// </value>
	public required string Parameters { get; init; }
}
