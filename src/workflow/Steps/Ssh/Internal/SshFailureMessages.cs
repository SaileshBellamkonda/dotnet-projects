// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh.Internal;

/// <summary>
/// Builds the text of a <see cref="StepFailureException"/> raised for a failed remote command or a refused local path.
/// </summary>
/// <remarks>
/// A <see cref="StepFailureException"/> message is persisted in the workflow history. The command line can carry
/// secrets (tokens, passwords in arguments), so it is never part of a message; the failing command is identified by
/// its position and the host instead.
/// </remarks>
internal static class SshFailureMessages
{
	/// <summary>Builds the message for a single command that exited unsuccessfully.</summary>
	/// <param name="host">The host the command ran on.</param>
	/// <param name="result">The command's result.</param>
	/// <param name="includeStandardError">Whether to append the captured standard error.</param>
	/// <returns>The failure message, without the command text.</returns>
	public static string CommandFailed(string host, SshCommandResultV1 result, bool includeStandardError)
	{
		ArgumentNullException.ThrowIfNull(result);

		string exitDescription = result.ExitStatus is null
			? $"was terminated by signal '{result.ExitSignal}'"
			: $"exited with status {result.ExitStatus.Value.ToString(CultureInfo.InvariantCulture)}";
		string message = $"Command on host '{host}' {exitDescription}.";
		if (includeStandardError && !string.IsNullOrEmpty(result.Error))
		{
			message += $" Standard error: {result.Error}";
		}

		return message;
	}

	/// <summary>Builds the message for a command that did not end within its timeout.</summary>
	/// <param name="host">The host the command ran on.</param>
	/// <param name="commandTimeout">The timeout of the command.</param>
	/// <param name="commandNumber">The 1-based position of the command in a script, or <see langword="null"/> for a single command.</param>
	/// <returns>The failure message, without the command text.</returns>
	public static string CommandTimedOut(string host, TimeSpan commandTimeout, int? commandNumber)
	{
		string subject = commandNumber is null
			? $"Command on host '{host}'"
			: $"Script execution failed on host '{host}': command {commandNumber.Value.ToString(CultureInfo.InvariantCulture)}";
		return $"{subject} timed out after {commandTimeout.ToString("c", CultureInfo.InvariantCulture)}.";
	}

	/// <summary>Builds the message for a <c>LocalPath</c> that is not allowed.</summary>
	/// <param name="localPath">The path of the request.</param>
	/// <param name="refusal">Why it was refused.</param>
	/// <returns>The failure message.</returns>
	public static string LocalPathRejected(string localPath, ConfinedPathException refusal)
	{
		ArgumentNullException.ThrowIfNull(refusal);

		string reason = refusal.Reason switch
		{
			ConfinedPathReason.NoRoots => "no SshOptions.AllowedLocalRoots are configured, so every LocalPath is rejected",
			ConfinedPathReason.NotAbsolute => "it is not an absolute path",
			ConfinedPathReason.TooManyLinks => "it resolves through too many nested symlinks",
			ConfinedPathReason.UnresolvableLink => $"'{refusal.Component}' is a reparse point this provider cannot resolve",
			// The steps configure no read-only root, so what is left is a path outside the roots.
			_ => "it does not resolve inside any configured SshOptions.AllowedLocalRoots",
		};

		return $"LocalPath '{localPath}' is not allowed: {reason}.";
	}

	/// <summary>Builds the message for a script whose commands did not all succeed.</summary>
	/// <param name="host">The host the script ran on.</param>
	/// <param name="firstFailure">The first command that failed, or <see langword="null"/> if no command reported a result.</param>
	/// <param name="commandNumber">The 1-based position of <paramref name="firstFailure"/> in the script.</param>
	/// <returns>The failure message, without any command text.</returns>
	public static string ScriptFailed(string host, SshCommandResultV1? firstFailure, int commandNumber)
		=> firstFailure is null
			? "Script execution did not complete: a command's channel closed before reporting an exit status."
			: $"Script execution failed on host '{host}': command {commandNumber.ToString(CultureInfo.InvariantCulture)} " +
				$"exited with status {firstFailure.ExitStatus?.ToString(CultureInfo.InvariantCulture) ?? "null"}.";
}
