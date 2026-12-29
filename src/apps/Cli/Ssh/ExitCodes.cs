// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>
/// The process exit codes of the tool.
/// </summary>
internal static class ExitCodes
{
	/// <summary>The command ran.</summary>
	internal const int SUCCESS = 0;

	/// <summary>The operation failed, such as a file that exists, a missing remote file or a port in use.</summary>
	internal const int OPERATION_FAILED = 1;

	/// <summary>The command line or the configuration is not acceptable.</summary>
	internal const int USAGE_ERROR = 2;

	/// <summary>The connection failed or the host key was not accepted.</summary>
	internal const int CONNECTION_FAILED = 3;

	/// <summary>The server did not accept the user.</summary>
	internal const int AUTHENTICATION_FAILED = 4;
}
