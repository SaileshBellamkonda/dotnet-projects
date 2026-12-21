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
	/// Gets the scripts of the transaction of the failed one, that one included, in the order of the plan. They were rolled
	/// back, unless <see cref="EndedTransaction"/> says that their state is unknown.
	/// </summary>
	internal IReadOnlyList<DatabaseScript> Group { get; init; } = [];

	/// <summary>
	/// Gets a value indicating whether the script ended the transaction itself, so that what it did may already be committed.
	/// <see cref="SqlState"/> and <see cref="Message"/> are empty when the script raised no error.
	/// </summary>
	internal bool EndedTransaction { get; init; }

	/// <summary>
	/// Gets a value indicating whether it cannot be told if the transaction of <see cref="Group"/> committed.
	/// </summary>
	internal bool OutcomeUnknown { get; init; }

	/// <summary>
	/// Gets what stopped the run when the server did not report an error of the script, for example a lost connection or a
	/// cancellation; otherwise <see langword="null"/>. Its message can hold parts of the connection string.
	/// </summary>
	internal Exception? Interruption { get; init; }

	/// <summary>
	/// Gets the version that the schema of the failed script had, when that script was replayed.
	/// </summary>
	/// <value><see langword="null"/> when the script was not replayed; 0 when its schema was not installed.</value>
	internal int? ReplayedFromVersion { get; init; }
}
