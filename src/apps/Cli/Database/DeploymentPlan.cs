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
}
