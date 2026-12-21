// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The process exit codes of the tool.
/// </summary>
internal static class ExitCodes
{
	/// <summary>
	/// The command ran; for <c>apply</c>, every pending script was applied or none was pending.
	/// </summary>
	internal const int SUCCESS = 0;

	/// <summary>
	/// A script failed, or the database could not be reached or refused a statement; the reason is on standard error.
	/// </summary>
	internal const int DEPLOYMENT_ERROR = 1;

	/// <summary>
	/// The command line, the connection string, the selected schema or the folder of the scripts is not acceptable; one line
	/// was printed on standard error.
	/// </summary>
	internal const int USAGE_ERROR = 2;

	/// <summary>
	/// The run was interrupted (Ctrl+C); the conventional code of a process ended by the interrupt signal.
	/// </summary>
	internal const int CANCELLED = 130;
}
