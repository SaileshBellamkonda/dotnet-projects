// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>
/// A named connection to an external service: what kind of service it is, how to reach it and which steps may use it.
/// </summary>
public sealed record ConnectionDefinition
{
	/// <summary>Gets the name of the connection: 1 to 64 letters, digits, <c>.</c>, <c>_</c> or <c>-</c>.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the type of the connection, an open string such as <c>http</c> or <c>imap</c>.</summary>
	public required string Type { get; init; }

	/// <summary>Gets the settings. A key uses <c>:</c> between levels and compares without case.</summary>
	public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets the names and patterns of the steps that may use the connection; empty admits every caller of an unguarded type.</summary>
	public IReadOnlyList<string> AllowedSteps { get; init; } = [];

	/// <summary>Gets the prefixes of the step names that own the type of the connection; empty when the type is not guarded.</summary>
	public IReadOnlyList<string> OwnerStepPrefixes { get; init; } = [];

	/// <summary>Decides whether a step may use the connection.</summary>
	/// <param name="stepName">The registered name of the step, a service key prefix included, or <see langword="null"/> when the caller has none.</param>
	/// <returns><see langword="true"/> when the step may use the connection.</returns>
	public bool AllowsStep(string? stepName) => throw new NotImplementedException();
}
