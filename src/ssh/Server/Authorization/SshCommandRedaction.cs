// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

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
	private const string NOT_RECORDED = "[command not recorded]";

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A redactor is a plug-in; with one that fails, nothing of the line is stored.")]
	public string Redact(string command)
	{
		if (redactor is null)
		{
			return command;
		}

		try
		{
			return redactor.Redact(command) ?? NOT_RECORDED;
		}
		catch (Exception exception)
		{
			// The type alone: the message of the exception may quote the line.
			SshServerLog.PluginFailed(logger, "command redactor", SshServerTelemetry.ErrorType(exception));

			return NOT_RECORDED;
		}
	}

	/// <summary>Gives what may be stored of what a request names, which for <c>exec</c> is a command line.</summary>
	public string? Target(SshAuthorizationRequest request) =>
		request is { RequestName: SshSessionRequestNames.EXEC, Target: { } command } ? Redact(command) : request.Target;
}
