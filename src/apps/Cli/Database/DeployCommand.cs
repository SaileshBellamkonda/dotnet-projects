// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The command of a command line.
/// </summary>
internal enum DeployCommand
{
	/// <summary>
	/// Print the help.
	/// </summary>
	Help,

	/// <summary>
	/// Show the installed and available version of each schema.
	/// </summary>
	Status,

	/// <summary>
	/// List the scripts that <see cref="Apply"/> would run.
	/// </summary>
	Plan,

	/// <summary>
	/// Run the pending scripts.
	/// </summary>
	Apply,

	/// <summary>
	/// Build the indexes that the log table still misses on its partitions.
	/// </summary>
	IndexLogs,

	/// <summary>
	/// Compare the log entries with their signed checkpoints.
	/// </summary>
	VerifyLogs,
}
