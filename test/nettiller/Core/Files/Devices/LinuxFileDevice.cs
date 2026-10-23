// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// A scripted Linux shell with a directory of files: it answers the commands the Linux platform sends
/// (the <c>sh -c</c> scripts for existence, the staging directory, permissions, move, and delete, and <c>wc</c>, <c>df</c>, <c>sha256sum</c>) from a file table that a fake file transfer provider updates
/// through <see cref="Receive"/>.
/// </summary>
/// <remarks>
/// Commands are split into words the way a POSIX shell does (single quotes, an escaped quote or backslash), so the device treats the file name it was given exactly as a shell
/// would. A <c>sh -c</c> script is recognized by its text (the constants of this class, which are frozen copies of the scripts that the command set of the Linux driver package sends) and its effect is played from the file table; the scripts
/// themselves are run by a real shell in the tests of that package. <see cref="Commands"/> holds the command lines exactly as they were sent (the script text
/// is part of them), so an assertion that a command was never sent looks at the real wire form.
/// </remarks>
[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "sha256sum prints digests in lower case; the fake device must do the same to prove the comparison ignores case.")]
internal sealed class LinuxFileDevice
{
	/// <summary>The script that tells whether a file or a link exists; the argument is the path.</summary>
	private const string EXISTS_SCRIPT = """if test -e "$1" || test -h "$1"; then echo NETTILLER_""EXISTS; else echo NETTILLER_""ABSENT; fi""";

	/// <summary>The script that gives the staged file the mode of the destination, or restricts it; the arguments are the staged file and the destination.</summary>
	private const string MODE_SCRIPT = """m=$(stat -L -c %a -- "$2" 2>/dev/null); r=COPIED; case $m in ""|*[!0-7]*) m=600; r=RESTRICTED; test -e "$2" || { m=; r=DEFAULT; };; *) m=$(printf %o $((0$m&0777)));; esac; test -z "$m" || chmod -- "$m" "$1" 2>/dev/null || r=FAILED; echo NETTILLER_""MODE_$r""";

	/// <summary>The script that creates the private staging directory; the argument is the directory.</summary>
	private const string STAGE_SCRIPT = """umask 077 && mkdir -m 700 -- "$1" && echo NETTILLER_""STAGED""";

	/// <summary>The script that moves the staged file into place and removes its directory; the arguments are the staged file, the destination and the staging directory.</summary>
	private const string MOVE_SCRIPT = """test ! -d "$2" && mv -f -- "$1" "$2" && { rmdir -- "$3" 2>/dev/null; echo NETTILLER_""MOVED; }""";

	/// <summary>The script that deletes a file; the argument is the path.</summary>
	private const string DELETE_SCRIPT = """rm -f -- "$1" 2>/dev/null""";

	/// <summary>The script that deletes a staged file and its directory; the arguments are the staged file and the staging directory.</summary>
	private const string DELETE_STAGED_SCRIPT = """rm -f -- "$1" 2>/dev/null; rmdir -- "$2" 2>/dev/null""";

	private readonly LinuxShellScript _script = new("root", "linux01", sudoPassword: null);

	/// <summary>Gets the files by absolute path.</summary>
	public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the paths that are directories.</summary>
	public HashSet<string> Directories { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the permission bits of the directories the device created (the staging directories), as the octal digits <c>stat -c %a</c> prints.</summary>
	public Dictionary<string, string> DirectoryModes { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the files the SCP server received, in order, with the mode of the directory each was written into at that moment (<see langword="null"/> for a directory the device did not create).</summary>
	public List<(string Path, string? DirectoryMode)> Received { get; } = [];

	/// <summary>Gets or sets whether <c>mkdir</c> fails (a destination directory that cannot be written): the staging script prints an error and no marker.</summary>
	public bool StageFails { get; set; }

	/// <summary>Gets or sets a hook that sees every command line before the device answers it and returns how long the answer is delayed on the fake clock (the effect of the command is applied at once, like a device that completes it after the client stopped waiting); the hook may cancel a token.</summary>
	public Func<string, TimeSpan>? ReplyDelay { get; set; }

	/// <summary>Gets or sets the free space in 1024-byte blocks that <c>df</c> reports.</summary>
	public long FreeKilobytes { get; set; } = 500_000;

	/// <summary>Gets or sets the file system name in the first column of <c>df</c> (it may contain spaces).</summary>
	public string FileSystemName { get; set; } = "/dev/sda1";

	/// <summary>Gets or sets a line the shell prints before the output of <c>wc</c>, <c>df</c>, and <c>sha256sum</c> (a warning, a banner).</summary>
	public string Noise { get; set; } = string.Empty;

	/// <summary>Gets or sets whether <c>mv</c> fails (prints an error and no marker) and leaves the files where they are.</summary>
	public bool MoveFails { get; set; }

	/// <summary>Gets or sets whether the login shell does not run the <c>sh -c</c> scripts: they print an error and no marker, like a shell that cannot parse the command line.</summary>
	public bool ScriptsFail { get; set; }

	/// <summary>Gets or sets whether the permission step prints nothing (the move that follows still works), so the platform cannot tell what became of the mode.</summary>
	public bool ModeStepSilent { get; set; }

	/// <summary>Gets or sets whether <c>wc</c>, <c>df</c>, and <c>sha256sum</c> print only an error and no number, table, or digest, like a shell that cannot run the command line.</summary>
	public bool QueriesFail { get; set; }

	/// <summary>Gets or sets whether <c>stat</c> cannot report a mode (a minimal system without the applet).</summary>
	public bool StatUnavailable { get; set; }

	/// <summary>Gets or sets whether <c>chmod</c> fails.</summary>
	public bool ChmodFails { get; set; }

	/// <summary>Gets the permission bits of files by absolute path, as the octal digits <c>stat -c %a</c> prints (a file with no entry has <c>644</c>, the mode SCP creates); the mode step and the move update it.</summary>
	public Dictionary<string, string> Modes { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the moves the device carried out, in order: the staged path and the destination.</summary>
	public List<(string From, string To)> Moves { get; } = [];

	/// <summary>Gets digests to print instead of the real SHA-256, by path.</summary>
	public Dictionary<string, string> HashOverrides { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the commands the device received, in order.</summary>
	public List<string> Commands { get; } = [];

	/// <summary>Creates the transport that plays this device.</summary>
	/// <param name="time">The fake clock.</param>
	/// <returns>The transport.</returns>
	public ScriptedDeviceTransport Attach(ManualTimeProvider time)
	{
		ScriptedDeviceTransport transport = _script.Attach(time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = data =>
		{
			string line = data.TrimEnd('\r', '\n');
			TimeSpan delay = ReplyDelay?.Invoke(line) ?? TimeSpan.Zero;
			IReadOnlyList<ScriptChunk>? answer = Answer(line, delay);
			if (answer is not null)
			{
				Commands.Add(line);
				return answer;
			}

			return inner(data);
		};
		return transport;
	}

	/// <summary>Splits a command line into words like a POSIX shell: single quotes, a backslash-escaped quote, and <c>;</c> as its own word.</summary>
	/// <param name="line">The command line.</param>
	/// <returns>The words after quote removal.</returns>
	internal static List<string> Words(string line)
	{
		List<string> words = [];
		StringBuilder current = new();
		bool inWord = false;
		bool quoted = false;
		for (int i = 0; i < line.Length; i++)
		{
			char c = line[i];
			if (quoted)
			{
				if (c == '\'')
				{
					quoted = false;
				}
				else
				{
					current.Append(c);
				}

				continue;
			}

			switch (c)
			{
				case '\'':
					quoted = true;
					inWord = true;
					break;
				case '\\' when i + 1 < line.Length:
					current.Append(line[++i]);
					inWord = true;
					break;
				case ' ' or ';':
					if (inWord)
					{
						words.Add(current.ToString());
						current.Clear();
						inWord = false;
					}

					if (c == ';')
					{
						words.Add(";");
					}

					break;
				default:
					current.Append(c);
					inWord = true;
					break;
			}
		}

		if (inWord)
		{
			words.Add(current.ToString());
		}

		return words;
	}

	private static IReadOnlyList<ScriptChunk> Say(string text, TimeSpan delay) => [new ScriptChunk(text, delay)];

	private static string Prefix(string[] words, int count) => string.Join(' ', words.Take(count));

	private IReadOnlyList<ScriptChunk>? Answer(string line, TimeSpan delay)
	{
		string echo = line + "\r\n";
		string noise = Noise.Length > 0 ? Noise + "\r\n" : string.Empty;
		string prompt = _script.Prompt;
		string[] words = [.. Words(line)];

		// sh -c '<script>' nettiller <path>...: the scripts of the platform, played from the file table.
		if (words is ["sh", "-c", { } script, "nettiller", .. string[] arguments])
		{
			return Say(echo + RunScript(script, arguments) + prompt, delay);
		}

		if (QueriesFail && words is ["wc" or "df" or "sha256sum", ..])
		{
			return Say(echo + "bash: syntax error near unexpected token `newline'\r\n" + prompt, delay);
		}

		if (words is ["wc", "-c", "<", { } sizePath])
		{
			return Say(echo + noise + (Files.TryGetValue(sizePath, out byte[]? content) ? $"{content.Length}\r\n" : $"bash: {sizePath}: No such file or directory\r\n") + prompt, delay);
		}

		if (Prefix(words, 2) == "df -Pk")
		{
			return Say(echo + noise + $"Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n{FileSystemName}         1000000  500000 {FreeKilobytes,9} 50% /var\r\n" + prompt, delay);
		}

		// The platform reads the file from standard input, so the name is not printed.
		if (words is ["sha256sum", "<", { } hashPath])
		{
			if (!Files.TryGetValue(hashPath, out byte[]? content))
			{
				return Say(echo + $"bash: {hashPath}: No such file or directory\r\n" + prompt, delay);
			}

			return Say(echo + noise + $"{DigestOf(hashPath, content)}  -\r\n" + prompt, delay);
		}

		return null;
	}

	/// <summary>Plays one of the fixed scripts and returns what it prints (with its line ends); an unknown script prints a shell error.</summary>
	private string RunScript(string script, string[] arguments)
	{
		if (ScriptsFail)
		{
			return "sh: 1: syntax error: unexpected end of file\r\n";
		}

		switch (script)
		{
			case EXISTS_SCRIPT:
				return (Files.ContainsKey(arguments[0]) || Directories.Contains(arguments[0]) ? "NETTILLER_EXISTS" : "NETTILLER_ABSENT") + "\r\n";
			case MODE_SCRIPT:
				string step = PlayModeStep(arguments[0], arguments[1]);
				return ModeStepSilent ? string.Empty : step + "\r\n";
			case STAGE_SCRIPT:
				return PlayStage(arguments[0]);
			case MOVE_SCRIPT:
				return PlayMove(arguments[0], arguments[1], arguments[2]);
			case DELETE_SCRIPT:
				_ = Files.Remove(arguments[0]);
				_ = Modes.Remove(arguments[0]);
				return string.Empty;
			case DELETE_STAGED_SCRIPT:
				_ = Files.Remove(arguments[0]);
				_ = Modes.Remove(arguments[0]);
				RemoveDirectoryIfEmpty(arguments[1]);
				return string.Empty;
			default:
				return "sh: 1: unexpected script\r\n";
		}
	}

	/// <summary>Plays the permission step: copy the mode of the destination to the staged file, or restrict it, or leave it, and name which.</summary>
	private string PlayModeStep(string staged, string destination)
	{
		bool destinationExists = Files.ContainsKey(destination) || Directories.Contains(destination);
		if (!destinationExists)
		{
			return "NETTILLER_MODE_DEFAULT";
		}

		if (ChmodFails)
		{
			return "NETTILLER_MODE_FAILED";
		}

		if (StatUnavailable)
		{
			Modes[staged] = "600";
			return "NETTILLER_MODE_RESTRICTED";
		}

		// stat -c %a prints the special bits in front (4755); the script keeps only the last three digits.
		string mode = Modes.GetValueOrDefault(destination, "644");
		Modes[staged] = mode.Length > 3 ? mode[^3..] : mode;
		return "NETTILLER_MODE_COPIED";
	}

	/// <summary>Plays the creation of the private staging directory: <c>mkdir</c> without <c>-p</c> refuses a name that is taken, and the directory has mode 700.</summary>
	private string PlayStage(string directory)
	{
		if (StageFails)
		{
			return $"mkdir: cannot create directory '{directory}': Permission denied\r\n";
		}

		if (Directories.Contains(directory) || Files.ContainsKey(directory))
		{
			return $"mkdir: cannot create directory '{directory}': File exists\r\n";
		}

		_ = Directories.Add(directory);
		DirectoryModes[directory] = "700";
		return "NETTILLER_STAGED\r\n";
	}

	/// <summary>Removes a directory the way <c>rmdir</c> does: only when nothing is inside it, and silently otherwise.</summary>
	private void RemoveDirectoryIfEmpty(string directory)
	{
		if (Files.Keys.Any(path => path.StartsWith(directory + "/", StringComparison.Ordinal)))
		{
			return;
		}

		_ = Directories.Remove(directory);
		_ = DirectoryModes.Remove(directory);
	}

	/// <summary>
	/// Plays what the SCP server does with an uploaded file: writes it into the directory it was sent to. A staging directory (<c>.nettiller-*.part</c>) that was not created first does not exist, so the copy
	/// fails like <c>scp</c> does; the mode of the directory at that moment is recorded in <see cref="Received"/>.
	/// </summary>
	/// <param name="remotePath">The absolute path of the file.</param>
	/// <param name="content">The content.</param>
	/// <exception cref="DeviceFileTransferException">The directory of a staged file does not exist.</exception>
	public void Receive(string remotePath, byte[] content)
	{
		ArgumentNullException.ThrowIfNull(remotePath);
		ArgumentNullException.ThrowIfNull(content);

		int slash = remotePath.LastIndexOf('/');
		string directory = slash > 0 ? remotePath[..slash] : string.Empty;
		string directoryName = directory[(directory.LastIndexOf('/') + 1)..];
		bool staging = directoryName.StartsWith(".nettiller-", StringComparison.Ordinal) && directoryName.EndsWith(".part", StringComparison.Ordinal);
		if (staging && !Directories.Contains(directory))
		{
			throw new DeviceFileTransferException("The SCP upload failed.");
		}

		Received.Add((remotePath, DirectoryModes.GetValueOrDefault(directory)));
		Files[remotePath] = content;
	}

	/// <summary>Plays the move: refuses a directory, fails like mv when told to, otherwise the staged file (and its mode) replaces the destination and the emptied staging directory is removed.</summary>
	private string PlayMove(string staged, string destination, string stagingDirectory)
	{
		if (Directories.Contains(destination))
		{
			return string.Empty;
		}

		if (MoveFails || !Files.TryGetValue(staged, out byte[]? content))
		{
			return $"mv: cannot move '{staged}' to '{destination}': Permission denied\r\n";
		}

		Files[destination] = content;
		_ = Files.Remove(staged);
		if (Modes.Remove(staged, out string? mode))
		{
			Modes[destination] = mode;
		}
		else
		{
			_ = Modes.Remove(destination);
		}

		Moves.Add((staged, destination));
		RemoveDirectoryIfEmpty(stagingDirectory);
		return "NETTILLER_MOVED\r\n";
	}

	private string DigestOf(string path, byte[] content) =>
		HashOverrides.TryGetValue(path, out string? overridden) ? overridden : Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
}
