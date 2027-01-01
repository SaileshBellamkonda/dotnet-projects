// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// One change to a file that a full test run is expected to catch.
/// </summary>
internal sealed record Fault
{
	/// <summary>
	/// Gets the name of the fault.
	/// </summary>
	/// <value>A short unique id.</value>
	public required string Id { get; init; }

	/// <summary>
	/// Gets the file the fault changes.
	/// </summary>
	/// <value>The path relative to the repository.</value>
	public required string File { get; init; }

	/// <summary>
	/// Gets the text to replace.
	/// </summary>
	/// <value>Text that occurs exactly once in the file.</value>
	public required string Text { get; init; }

	/// <summary>
	/// Gets the text put in its place.
	/// </summary>
	/// <value>The faulty text.</value>
	public required string Replacement { get; init; }
}

/// <summary>
/// The content of a fault file.
/// </summary>
internal sealed record FaultSet
{
	/// <summary>
	/// Gets the faults.
	/// </summary>
	/// <value>The faults in the order they are run.</value>
	public required IReadOnlyList<Fault> Faults { get; init; }
}
