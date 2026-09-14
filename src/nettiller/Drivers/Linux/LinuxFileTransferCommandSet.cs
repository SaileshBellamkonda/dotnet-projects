// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// The file transfer hooks of a Linux shell (<c>linux</c>).
/// </summary>
/// <remarks>
/// <para>
/// The default file system is <c>/var/tmp</c>. Every path is single-quoted before it is interpolated into a command (see <see cref="ShellQuote"/>), the space check uses <c>df -Pk</c> (POSIX format, one line per
/// file system, so a long device name cannot wrap and shift the columns), and the hash is <c>sha256sum</c>.
/// </para>
/// <para>
/// No result is decided by comparing a file name in the device's output: the shell on a terminal quotes or escapes special
/// names (GNU <c>ls</c> prints <c>'my file.bin'</c>, GNU <c>sha256sum</c> prefixes a name that contains a backslash), so a name
/// comparison fails for exactly the names that need care. The size and the hash are read from standard input (no name is printed),
/// the free space is read from the columns next to the capacity, and every decision is a fixed marker (written in the command with
/// a split word, so the echo of the command never contains it) that must be a whole output line.
/// </para>
/// <para>
/// The commands that decide or change something (existence, the creation of the staging directory, the permission step and the move of a staged file, and the deletes) do not
/// run in the login shell: each is a fixed script for <c>sh -c</c> that receives the paths as positional parameters, so the shell of
/// the account (bash, zsh, fish, an alias of <c>mv</c> or <c>rm</c>) never interprets the script, only the quoted words around it, and a
/// path is never part of the script text. Existence prints <c>EXISTS</c> or <c>ABSENT</c>; a reply with neither (a shell that did not run
/// the script) is an error and never "the file is missing", so a shell that cannot run the command makes <see cref="FileExistsAsync"/> fail
/// instead of letting an upload without <see cref="FileTransferRequest.Overwrite"/> replace a file. The size, space, and hash queries
/// read the device's output and fail when it holds no number or digest, so they need no wrapper. The paths reach the shell through
/// <see cref="ShellQuote"/>, which is read the same way by POSIX shells and by fish (reasoned about, not run: the tests have no fish). csh and tcsh
/// are not supported: they expand <c>!</c> inside single quotes, which the permission script contains (its outcome is then reported as unknown),
/// and the prompt of the Linux driver does not match theirs. The commands on the device are <c>sh</c>, <c>test</c>, <c>mkdir</c>, <c>mv</c>, <c>rmdir</c>, <c>rm</c>,
/// <c>stat</c>, <c>chmod</c>, <c>wc</c>, <c>df</c>, and <c>sha256sum</c>.
/// </para>
/// <para>
/// The one thing the login shell does read is the path that the provider quotes into the <c>scp</c> command (the staging file of an upload, the file of a download).
/// A POSIX shell reads a backslash inside single quotes literally and fish reads it as an escape (<c>\\</c> and <c>\'</c>), so a path with a backslash could name another file there.
/// <see cref="ValidateChannelPath"/> therefore refuses a backslash anywhere in the remote path of a transfer, in either direction (the destination's own file name never reaches SCP,
/// but one rule is easier to state and to rely on than a rule per position).
/// </para>
/// <para>
/// Uploads are staged: the file is sent into a private staging directory next to the destination (<c>.nettiller-&lt;token&gt;.part/upload</c>, the directory created with
/// <c>mkdir -m 700</c> under <c>umask 077</c>, so it is <c>0700</c> from the moment it exists and no other account can read the new content while it is copied, hashed, and given its
/// mode; the file itself is sent with the SCP header mode <c>0600</c>) and moved over the
/// destination with <c>mv</c> (one <c>rename</c> on one file system, because the directory is inside the destination's directory) once the copy is complete; then the staging directory is
/// removed. The directory name holds a random GUID and <c>mkdir</c> refuses a name that is taken, so a directory that was not created by this transfer is never used or
/// removed. With <see cref="FileTransferRequest.VerifyHash"/>
/// on, the hash of the staged file is compared first, so an overwritten file is replaced only by a file whose content was verified; with it
/// off nothing checks the staged file, and it is moved as soon as the copy ended without an error. Either way a failed, cancelled, or timed-out
/// copy, and a hash that does not match, never leave a truncated file at the destination. The moved file is a new file: it is owned by the SCP
/// login, and a symbolic link at the destination is replaced by the file instead of being written through. The destination directory must therefore
/// be writable. Before the move the permission bits of the file being replaced (<c>stat -L -c %a</c>, masked to <c>0777</c>, so setuid, setgid, and
/// sticky bits are never copied) are copied to the staged file, so a file keeps its permissions (a <c>0600</c> file stays private and an executable stays
/// executable); when the mode cannot be read the staged file is set to owner only (<c>0600</c>), and when it cannot be set at all the file
/// keeps the mode the server created it with (see <see cref="StagedFilePermissions"/>). None of that fails the transfer. The owner and group, extended
/// attributes, and ACLs of the replaced file are not carried over.
/// </para>
/// </remarks>
internal sealed partial class LinuxFileTransferCommandSet : FileTransferCommandSet
{
	private const string EXISTS_MARKER = "NETTILLER_EXISTS";

	private const string ABSENT_MARKER = "NETTILLER_ABSENT";

	private const string MOVED_MARKER = "NETTILLER_MOVED";

	private const string STAGED_MARKER = "NETTILLER_STAGED";

	/// <summary>The start of the name of a staging directory (the name is <c>.nettiller-&lt;token&gt;.part</c>).</summary>
	private const string STAGING_PREFIX = ".nettiller-";

	/// <summary>The end of the name of a staging directory.</summary>
	private const string STAGING_SUFFIX = ".part";

	/// <summary>The name of the staged file inside its staging directory.</summary>
	private const string STAGED_FILE_NAME = "upload";

	private const string MODE_COPIED_MARKER = "NETTILLER_MODE_COPIED";

	private const string MODE_DEFAULT_MARKER = "NETTILLER_MODE_DEFAULT";

	private const string MODE_RESTRICTED_MARKER = "NETTILLER_MODE_RESTRICTED";

	private const string MODE_FAILED_MARKER = "NETTILLER_MODE_FAILED";

	/// <summary>The name <c>sh -c</c> gets as <c>$0</c> (it appears in the shell's own error messages).</summary>
	private const string SCRIPT_NAME = "nettiller";

	/// <summary>
	/// Prints <c>EXISTS</c> when the path in <c>$1</c> exists (a dangling symbolic link exists too) and <c>ABSENT</c> when it does not.
	/// </summary>
	/// <remarks>
	/// The markers are written with an empty quote pair inside the word, so the echo of the command line never holds a marker. Like every script here this one holds no
	/// single quote and no backslash, so <see cref="ShellCommand"/> quotes it as one literal word. The two-argument form of <c>test</c> is never ambiguous, so a path that
	/// starts with a dash is safe (<c>test -e -- path</c> is an error in bash and dash); <c>-h</c> keeps a dangling symbolic link an existing file, as it is for <c>ls</c>.
	/// </remarks>
	internal const string EXISTS_SCRIPT = """if test -e "$1" || test -h "$1"; then echo NETTILLER_""EXISTS; else echo NETTILLER_""ABSENT; fi""";

	/// <summary>
	/// Copies the permission bits of the destination (<c>$2</c>) to the staged file (<c>$1</c>) and prints <c>MODE_COPIED</c>. Without a readable mode: <c>MODE_DEFAULT</c> when there
	/// is no destination (the staged file keeps its mode), else the staged file is restricted to its owner (<c>MODE_RESTRICTED</c>). <c>MODE_FAILED</c> when chmod failed.
	/// The mode is masked to <c>0777</c>, so a setuid, setgid, or sticky bit never moves onto a file of another owner; <c>stat -L</c> follows a symbolic link, whose own mode is <c>0777</c>.
	/// </summary>
	internal const string MODE_SCRIPT = """m=$(stat -L -c %a -- "$2" 2>/dev/null); r=COPIED; case $m in ""|*[!0-7]*) m=600; r=RESTRICTED; test -e "$2" || { m=; r=DEFAULT; };; *) m=$(printf %o $((0$m&0777)));; esac; test -z "$m" || chmod -- "$m" "$1" 2>/dev/null || r=FAILED; echo NETTILLER_""MODE_$r""";

	/// <summary>
	/// Creates the private staging directory <c>$1</c> and prints <c>STAGED</c>. It never uses <c>-p</c>, so a name that is taken (or a parent that is missing) is an error, and the
	/// mode is requested twice (<c>umask 077</c> and <c>-m 700</c>) so that an implementation that creates the directory first and restricts it afterwards still never shows it to another account.
	/// </summary>
	internal const string STAGE_SCRIPT = """umask 077 && mkdir -m 700 -- "$1" && echo NETTILLER_""STAGED""";

	/// <summary>
	/// Moves the staged file (<c>$1</c>) over the destination (<c>$2</c>), removes the staging directory (<c>$3</c>, best effort: it is empty by then) and prints <c>MOVED</c>; a directory at
	/// the destination would swallow the file (mv moves into it), so it is refused.
	/// </summary>
	internal const string MOVE_SCRIPT = """test ! -d "$2" && mv -f -- "$1" "$2" && { rmdir -- "$3" 2>/dev/null; echo NETTILLER_""MOVED; }""";

	/// <summary>Removes the file in <c>$1</c>; silent for a file that is already gone, and never removes a directory (its complaint is discarded).</summary>
	internal const string DELETE_SCRIPT = """rm -f -- "$1" 2>/dev/null""";

	/// <summary>Removes the staged file <c>$1</c> and then its staging directory <c>$2</c>; silent for what is already gone, and <c>rmdir</c> leaves a directory that is not empty alone.</summary>
	internal const string DELETE_STAGED_SCRIPT = """rm -f -- "$1" 2>/dev/null; rmdir -- "$2" 2>/dev/null""";

	/// <inheritdoc/>
	public override string Name => "linux";

	/// <inheritdoc/>
	public override FileHashAlgorithm HashAlgorithm => FileHashAlgorithm.Sha256;

	/// <inheritdoc/>
	public override bool StagesUploads => true;

	/// <inheritdoc/>
	/// <exception cref="DeviceFileTransferException">Thrown when the file system contains a control character, or is not an absolute directory.</exception>
	public override void ValidateFileSystem(string fileSystem)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);
		RejectControlCharacters(fileSystem, "file system");

		if (fileSystem.Length > 0 && fileSystem[0] != '/')
		{
			throw Fail("The file system of a Linux device must be an absolute directory.");
		}
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceFileTransferException">Thrown when the remote path contains a control character.</exception>
	public override void ValidateRemotePath(string remotePath)
	{
		ArgumentNullException.ThrowIfNull(remotePath);
		RejectControlCharacters(remotePath, "remote path");
	}

	/// <inheritdoc/>
	/// <remarks>A backslash anywhere in the path is refused: the provider quotes the path for the <c>scp</c> command with a backslash left inside single quotes, which fish reads as an escape. Nothing else needs refusing (see the remarks of the class).</remarks>
	/// <exception cref="DeviceFileTransferException">Thrown when the path contains a backslash.</exception>
	public override void ValidateChannelPath(string fullPath)
	{
		ArgumentNullException.ThrowIfNull(fullPath);

		if (fullPath.Contains('\\', StringComparison.Ordinal))
		{
			throw Fail("The remote path of an SCP transfer cannot contain a backslash: shells disagree about a backslash inside quotes.");
		}
	}

	/// <inheritdoc/>
	public override RemoteLocation Split(string remotePath)
	{
		ArgumentNullException.ThrowIfNull(remotePath);

		return remotePath.StartsWith('/') ? new RemoteLocation(string.Empty, remotePath) : new RemoteLocation(null, remotePath);
	}

	/// <inheritdoc/>
	public override string Join(string fileSystem, string path)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);
		ArgumentNullException.ThrowIfNull(path);

		return fileSystem.Length == 0 || path.StartsWith('/') ? path : $"{fileSystem.TrimEnd('/')}/{path}";
	}

	/// <inheritdoc/>
	public override Task<string> DetectFileSystemAsync(DeviceSession session, CancellationToken cancellationToken) =>
		Task.FromResult(DefaultFileSystem!);

	/// <inheritdoc/>
	/// <remarks>
	/// Fails closed: the answer is <see langword="false"/> only when the device printed the <c>ABSENT</c> marker, which proves that the script ran. A reply with neither marker
	/// (a login shell that did not run <c>sh -c</c>, a device that printed only an error) is a <see cref="DeviceFileTransferException"/>, never "the file does not exist".
	/// </remarks>
	public override async Task<bool> FileExistsAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);

		string output = await RunAsync(session, ExistsCommand(fullPath), null, cancellationToken).ConfigureAwait(false);
		if (ContainsLine(output, EXISTS_MARKER))
		{
			return true;
		}

		return ContainsLine(output, ABSENT_MARKER) ? false : throw Fail("The device did not report whether the file exists.");
	}

	/// <inheritdoc/>
	public override async Task<long> GetFileSizeAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);

		string output = await RunAsync(session, $"wc -c < {ShellQuote(fullPath)}", null, cancellationToken).ConfigureAwait(false);

		// wc reads standard input, so it prints only the count; ignore any other line (a login banner, a shell warning) around it. The count comes first:
		// the error text of a missing file names the path, so it is only looked at when there is no count.
		foreach (string line in output.Split('\n'))
		{
			if (long.TryParse(line.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long size))
			{
				return size;
			}
		}

		throw Fail(output.Contains("No such file", StringComparison.OrdinalIgnoreCase)
			? "The file was not found on the device."
			: "The size of the file could not be read.");
	}

	/// <inheritdoc/>
	public override async Task<long> GetFreeSpaceAsync(DeviceSession session, string fileSystem, string fullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(fileSystem);
		ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);

		string directory = fileSystem.Length > 0 ? fileSystem : ParentDirectory(fullPath);
		string output = await RunAsync(session, $"df -Pk -- {ShellQuote(directory)}", null, cancellationToken).ConfigureAwait(false);

		// POSIX format: 'Filesystem 1024-blocks Used Available Capacity Mounted on', then one line per file system. The file system name and the
		// mount point may contain spaces, so the columns are counted from the capacity ('50%', or '-'), which is preceded by three numbers.
		string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		for (int i = 0; i + 1 < lines.Length; i++)
		{
			if (IsNotHeaderLine(lines[i]))
			{
				continue;
			}

			if (TryReadAvailableKilobytes(lines[i + 1], out long kilobytes))
			{
				return kilobytes * 1024;
			}
		}

		throw Fail("The free space of the device file system could not be read.");
	}

	/// <inheritdoc/>
	public override async Task<string> GetRemoteHashAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);

		// Output: '<64 hex digits>  -'. The file is read from standard input so that no name is printed: GNU sha256sum starts the line with a
		// backslash (and escapes the name) when the name contains one, which would hide the digest from the match below.
		string output = await RunAsync(session, $"sha256sum < {ShellQuote(fullPath)}", HashTimeout, cancellationToken).ConfigureAwait(false);
		Match match = Sha256Digest().Match(output);
		return match.Success ? match.Groups["h"].Value : throw Fail("The device did not return a SHA-256 digest for the file.");
	}

	/// <inheritdoc/>
	/// <remarks>The staged file is <c>upload</c> inside the staging directory <c>.nettiller-&lt;token&gt;.part</c>, which is a sibling of the destination.</remarks>
	/// <exception cref="ArgumentException"><paramref name="token"/> holds a character that is not an ASCII letter or digit (it becomes part of a directory name).</exception>
	public override string GetStagingPath(string path, string token)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentException.ThrowIfNullOrWhiteSpace(token);

		if (!token.All(char.IsAsciiLetterOrDigit))
		{
			throw new ArgumentException("The staging token must be made of ASCII letters and digits.", nameof(token));
		}

		string name = $"{STAGING_PREFIX}{token}{STAGING_SUFFIX}/{STAGED_FILE_NAME}";
		int slash = path.LastIndexOf('/');
		return slash < 0 ? name : string.Concat(path.AsSpan(0, slash + 1), name);
	}

	/// <inheritdoc/>
	/// <remarks>Fails closed like the existence check: the directory exists only when the device printed the <c>STAGED</c> marker, which proves that the script ran and <c>mkdir</c> succeeded.</remarks>
	/// <exception cref="DeviceFileTransferException">Thrown when the device did not print the marker (the directory was not created).</exception>
	/// <exception cref="ArgumentException"><paramref name="stagedFullPath"/> is not a file inside a <c>.nettiller-*.part</c> directory.</exception>
	public override async Task PrepareStagingAsync(DeviceSession session, string stagedFullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentException.ThrowIfNullOrWhiteSpace(stagedFullPath);

		string output = await RunAsync(session, StageCommand(StagingDirectory(stagedFullPath)), null, cancellationToken).ConfigureAwait(false);
		if (!ContainsLine(output, STAGED_MARKER))
		{
			throw Fail("The device could not create the private staging directory for the upload.");
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Two commands: the permission step (best effort, see <see cref="StagedFilePermissions"/>), then the move, which also removes the staging directory (best effort: a directory that stays is
	/// empty and private, and never fails the move). A directory at the destination is refused by the move. The permission step comes first, so a file that is in place always has the mode it is going to keep.
	/// </remarks>
	/// <exception cref="DeviceFileTransferException">Thrown when the device could not move the uploaded file into place.</exception>
	public override async Task<StagedFilePermissions> CommitStagedFileAsync(DeviceSession session, string stagedFullPath, string fullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentException.ThrowIfNullOrWhiteSpace(stagedFullPath);
		ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);

		// Refuses a path that is not a staged file before the permission step sends anything to the device.
		_ = StagingDirectory(stagedFullPath);

		string modeOutput = await RunAsync(session, ModeCommand(stagedFullPath, fullPath), null, cancellationToken).ConfigureAwait(false);
		StagedFilePermissions permissions = ReadPermissions(modeOutput);

		string moveOutput = await RunAsync(session, MoveCommand(stagedFullPath, fullPath), null, cancellationToken).ConfigureAwait(false);
		return ContainsLine(moveOutput, MOVED_MARKER) ? permissions : throw Fail("The device could not move the uploaded file into place.");
	}

	/// <inheritdoc/>
	public override async Task DeleteStagedFileAsync(DeviceSession session, string stagedFullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentException.ThrowIfNullOrWhiteSpace(stagedFullPath);

		// rm -f and rmdir are silent for what is already gone; there is no output to check.
		_ = await RunAsync(session, DeleteStagedCommand(stagedFullPath), null, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public override async Task DeleteFileAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);

		// rm -f is silent for a file that is already gone (and never removes a directory); there is no output to check.
		_ = await RunAsync(session, DeleteCommand(fullPath), null, cancellationToken).ConfigureAwait(false);
	}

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
