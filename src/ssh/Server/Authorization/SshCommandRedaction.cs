// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Authorization;

/// <summary>
/// Gives what may be stored of a command line. Everything that stores one asks here; what runs or judges it does not.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshCommandRedaction(ISshCommandRedactor? redactor, ILogger logger)
{
	public string Redact(string command) => SshStoredCommand.Of(
		redactor,
		command,
		// The type alone: the message of the exception may quote the line.
		exception => SshServerLog.PluginFailed(logger, "command redactor", SshServerTelemetry.ErrorType(exception)));

	/// <summary>Gives what may be stored of what a request names, which for <c>exec</c> is a command line.</summary>
	public string? Target(SshAuthorizationRequest request) =>
		request is { RequestName: SshSessionRequestNames.EXEC, Target: { } command } ? Redact(command) : request.Target;
}
