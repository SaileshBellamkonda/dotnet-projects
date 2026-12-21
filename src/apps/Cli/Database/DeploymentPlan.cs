// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The scripts that a deployment would run.
/// </summary>
/// <param name="Groups">
/// The scripts in the order they run. A group holds a script that breaks a schema, followed by its repairs and by what the
/// repairs still need, and belongs together; every other group holds one script.
/// </param>
/// <param name="Refusal">Why the database cannot be deployed to, or <see langword="null"/>. A refused plan has no group.</param>
internal sealed record DeploymentPlan(IReadOnlyList<IReadOnlyList<DatabaseScript>> Groups, string? Refusal = null)
{
	/// <summary>
	/// Gets the scripts of all groups in the order they run.
	/// </summary>
	internal IReadOnlyList<DatabaseScript> Scripts => [.. Groups.SelectMany(static group => group)];

	/// <summary>
	/// Gets what was left out of the plan and why, one sentence for each schema.
	/// </summary>
	internal IReadOnlyList<string> Notices { get; init; } = [];

	/// <summary>
	/// Gets the names of the repair scripts that the plan holds although their schema was not selected.
	/// </summary>
	internal IReadOnlySet<string> Forced { get; init; } = FrozenSet<string>.Empty;

	/// <summary>
	/// Gets the names of the old scripts that are replayed, which run although a script that they had to precede is applied.
	/// </summary>
	/// <value>Empty unless the plan was asked to replay.</value>
	internal IReadOnlySet<string> Replayed { get; init; } = FrozenSet<string>.Empty;

	/// <summary>
	/// Gets the installed versions that the plan was made for.
	/// </summary>
	/// <value>The version of each schema; a schema that is absent is at 0.</value>
	internal IReadOnlyDictionary<string, int> Installed { get; init; } = FrozenDictionary<string, int>.Empty;
}
