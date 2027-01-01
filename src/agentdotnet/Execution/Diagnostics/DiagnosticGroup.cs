// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Represents the diagnostics that share an id and a message.
/// </summary>
public sealed record DiagnosticGroup
{
	/// <summary>Gets the diagnostic code.</summary>
	/// <value>The code.</value>
	public required string Id { get; init; }

	/// <summary>Gets the severity.</summary>
	/// <value>The most severe of the group.</value>
	public required BuildSeverity Severity { get; init; }

	/// <summary>Gets the message.</summary>
	/// <value>The redacted message on one line, cut to the limit.</value>
	public required string Message { get; init; }

	/// <summary>Gets the hint on how to fix it.</summary>
	/// <value>The hint, or <see langword="null"/> when none is known.</value>
	public string? FixHint { get; init; }

	/// <summary>Gets the link to the documentation.</summary>
	/// <value>The link, or <see langword="null"/>.</value>
	public Uri? HelpLink { get; init; }

	/// <summary>Gets where the diagnostic occurs.</summary>
	/// <value>The places, ordered by path and line.</value>
	public required IReadOnlyList<DiagnosticLocation> Locations { get; init; }

	/// <summary>Gets how many places are not listed.</summary>
	/// <value>The count.</value>
	public int OmittedLocations { get; init; }
}
