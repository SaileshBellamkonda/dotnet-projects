// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Represents the API comparison of one library, for one of its target frameworks or for the whole of it.
/// </summary>
public sealed record ApiProjectResult
{
	/// <summary>Gets the project file.</summary>
	/// <value>The full path.</value>
	public required string Project { get; init; }

	/// <summary>Gets the compared target framework.</summary>
	/// <value>The framework, or <see langword="null"/> when the result is about the project.</value>
	public string? Framework { get; init; }

	/// <summary>Gets the outcome.</summary>
	/// <value>The outcome.</value>
	public required CheckOutcome Outcome { get; init; }

	/// <summary>Gets why the comparison has this outcome when it lists no break.</summary>
	/// <value>The explanation, or <see langword="null"/>.</value>
	public string? Detail { get; init; }

	/// <summary>Gets the breaking changes, as the diagnostic id and its message.</summary>
	/// <value>The first changes.</value>
	public IReadOnlyList<string> Breaks { get; init; } = [];

	/// <summary>Gets the number of breaking changes that <see cref="Breaks"/> leaves out.</summary>
	/// <value>The count.</value>
	public int OmittedBreaks { get; init; }

	/// <summary>Gets the log of the command that decided the outcome.</summary>
	/// <value>The full path, or <see langword="null"/> when nothing was run.</value>
	public string? LogPath { get; init; }
}
