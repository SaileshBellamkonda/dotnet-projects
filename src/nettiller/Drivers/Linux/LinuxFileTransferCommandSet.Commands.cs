// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

internal sealed partial class LinuxFileTransferCommandSet
{
	/// <summary>Builds the command that reports whether a path exists.</summary>
	/// <param name="fullPath">The full remote path.</param>
	/// <returns>The command line, as it is sent to the shell.</returns>
	internal static string ExistsCommand(string fullPath) => ShellCommand(EXISTS_SCRIPT, fullPath);

	/// <summary>Builds the command that copies the permission bits of the destination to the staged file.</summary>
	/// <param name="stagedFullPath">The full remote path of the staged file.</param>
	/// <param name="fullPath">The full remote path of the destination.</param>
	/// <returns>The command line, as it is sent to the shell.</returns>
	internal static string ModeCommand(string stagedFullPath, string fullPath) => ShellCommand(MODE_SCRIPT, stagedFullPath, fullPath);

	/// <summary>Builds the command that creates the private staging directory.</summary>
	/// <param name="directory">The full remote path of the staging directory.</param>
	/// <returns>The command line, as it is sent to the shell.</returns>
	internal static string StageCommand(string directory) => ShellCommand(STAGE_SCRIPT, directory);

	/// <summary>Builds the command that moves the staged file over the destination and removes its staging directory.</summary>
	/// <param name="stagedFullPath">The full remote path of the staged file, inside its staging directory.</param>
	/// <param name="fullPath">The full remote path of the destination.</param>
	/// <returns>The command line, as it is sent to the shell.</returns>
	/// <exception cref="ArgumentException"><paramref name="stagedFullPath"/> is not inside a staging directory.</exception>
	internal static string MoveCommand(string stagedFullPath, string fullPath) => ShellCommand(MOVE_SCRIPT, stagedFullPath, fullPath, StagingDirectory(stagedFullPath));

	/// <summary>Builds the command that deletes a file.</summary>
	/// <param name="fullPath">The full remote path.</param>
	/// <returns>The command line, as it is sent to the shell.</returns>
	internal static string DeleteCommand(string fullPath) => ShellCommand(DELETE_SCRIPT, fullPath);

	/// <summary>Builds the command that deletes a staged file and its staging directory.</summary>
	/// <param name="stagedFullPath">The full remote path of the staged file, inside its staging directory.</param>
	/// <returns>The command line, as it is sent to the shell.</returns>
	/// <exception cref="ArgumentException"><paramref name="stagedFullPath"/> is not inside a staging directory.</exception>
	internal static string DeleteStagedCommand(string stagedFullPath) => ShellCommand(DELETE_STAGED_SCRIPT, stagedFullPath, StagingDirectory(stagedFullPath));

	/// <summary>Gets the staging directory of a staged file: the directory it is in, which must be named like the directories <see cref="GetStagingPath"/> makes (nothing else is ever removed).</summary>
	/// <param name="stagedFullPath">The full remote path of the staged file.</param>
	/// <returns>The full remote path of the staging directory.</returns>
	/// <exception cref="ArgumentException"><paramref name="stagedFullPath"/> is not a file inside a <c>.nettiller-*.part</c> directory.</exception>
	internal static string StagingDirectory(string stagedFullPath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(stagedFullPath);

		int fileSlash = stagedFullPath.LastIndexOf('/');
		if (fileSlash > 0 && fileSlash < stagedFullPath.Length - 1)
		{
			string directory = stagedFullPath[..fileSlash];
			string name = directory[(directory.LastIndexOf('/') + 1)..];
			if (name.Length > STAGING_PREFIX.Length + STAGING_SUFFIX.Length
				&& name.StartsWith(STAGING_PREFIX, StringComparison.Ordinal)
				&& name.EndsWith(STAGING_SUFFIX, StringComparison.Ordinal))
			{
				return directory;
			}
		}

		throw new ArgumentException("The path is not a staged file inside a staging directory.", nameof(stagedFullPath));
	}

	/// <summary>Builds a command that runs a fixed script under <c>sh -c</c>, with the values as positional parameters (<c>$1</c>, <c>$2</c>).</summary>
	/// <param name="script">The script; it holds no single quote and no backslash, and no value is ever part of it.</param>
	/// <param name="arguments">The values; each is quoted with <see cref="ShellQuote"/> as one word.</param>
	/// <returns>The command line, as it is sent to the login shell: <c>sh -c '&lt;script&gt;' nettiller '&lt;value&gt;' ...</c>.</returns>
	internal static string ShellCommand(string script, params ReadOnlySpan<string> arguments)
	{
		ArgumentNullException.ThrowIfNull(script);

		StringBuilder command = new("sh -c ");
		_ = command.Append(ShellQuote(script)).Append(' ').Append(SCRIPT_NAME);
		foreach (string argument in arguments)
		{
			_ = command.Append(' ').Append(ShellQuote(argument));
		}

		return command.ToString();
	}

	/// <summary>Quotes a value as a single shell word that POSIX shells and fish read the same way.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The value in single quotes; a single quote and a backslash are each written outside the quotes (<c>'\''</c> and <c>'\\'</c>).</returns>
	/// <remarks>
	/// Inside single quotes a POSIX shell takes every character literally, but fish treats <c>\'</c> and <c>\\</c> as escapes there, so a backslash left inside the
	/// quotes is read differently (and one before the closing quote keeps the string open). Closing the quotes around every backslash and every quote leaves
	/// none inside a quoted segment: <c>a\b</c> becomes <c>'a'\\'b'</c>, and <c>it's</c> becomes <c>'it'\''s'</c>.
	/// </remarks>
	internal static string ShellQuote(string value)
	{
		ArgumentNullException.ThrowIfNull(value);

		StringBuilder quoted = new(value.Length + 2);
		_ = quoted.Append('\'');
		foreach (char c in value)
		{
			_ = c switch
			{
				'\'' => quoted.Append("'\\''"),
				'\\' => quoted.Append("'\\\\'"),
				_ => quoted.Append(c),
			};
		}

		return quoted.Append('\'').ToString();
	}

	/// <summary>Reads the outcome of the permission step from the marker line it printed.</summary>
	private static StagedFilePermissions ReadPermissions(string output)
	{
		if (ContainsLine(output, MODE_FAILED_MARKER))
		{
			return StagedFilePermissions.Failed;
		}

		if (ContainsLine(output, MODE_RESTRICTED_MARKER))
		{
			return StagedFilePermissions.Restricted;
		}

		if (ContainsLine(output, MODE_COPIED_MARKER))
		{
			return StagedFilePermissions.Copied;
		}

		return ContainsLine(output, MODE_DEFAULT_MARKER) ? StagedFilePermissions.Default : StagedFilePermissions.Unknown;
	}

	/// <summary>Tests whether a marker is one whole line of the output (a marker inside a longer line, such as an echoed command or a path, does not count).</summary>
	private static bool ContainsLine(string output, string marker)
	{
		foreach (string line in output.Split('\n'))
		{
			if (string.Equals(line.Trim(), marker, StringComparison.Ordinal))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Reads the Available column of a <c>df -Pk</c> data line, counting from the capacity column.</summary>
	private static bool TryReadAvailableKilobytes(string line, out long kilobytes)
	{
		kilobytes = 0;
		string[] columns = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 3; i < columns.Length; i++)
		{
			if (IsCapacity(columns[i])
				&& long.TryParse(columns[i - 1], NumberStyles.None, CultureInfo.InvariantCulture, out kilobytes)
				&& long.TryParse(columns[i - 2], NumberStyles.None, CultureInfo.InvariantCulture, out _)
				&& long.TryParse(columns[i - 3], NumberStyles.None, CultureInfo.InvariantCulture, out _))
			{
				return true;
			}
		}

		kilobytes = 0;
		return false;
	}

	private static bool IsCapacity(string column) =>
		column == "-" || (column.Length > 1 && column[^1] == '%' && column.AsSpan(0, column.Length - 1).IndexOfAnyExceptInRange('0', '9') < 0);

	private static string ParentDirectory(string fullPath)
	{
		int index = fullPath.LastIndexOf('/');
		return index <= 0 ? "/" : fullPath[..index];
	}

	[GeneratedRegex(@"(?m)^\s*(?<h>[0-9a-fA-F]{64})(?![0-9a-fA-F])", RegexOptions.CultureInvariant, 500)]
	private static partial Regex Sha256Digest();
}
