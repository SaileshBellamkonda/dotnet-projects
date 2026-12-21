// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The script that stopped a deployment, and why.
/// </summary>
/// <param name="Script">The script that failed. Its transaction was rolled back.</param>
/// <param name="SqlState">
/// The error code of the server, for example <c>SV001</c> (wrong order) or <c>SV002</c> (a needed schema is missing or too
/// old).
/// </param>
/// <param name="Message">The message of the server. It holds nothing of the connection string.</param>
internal sealed record ScriptFailure(DatabaseScript Script, string SqlState, string Message)
{
	/// <summary>
	/// Gets the scripts of the rolled back transaction, the failed one included, in the order of the plan.
	/// </summary>
	internal IReadOnlyList<DatabaseScript> RolledBack { get; init; } = [];
}
