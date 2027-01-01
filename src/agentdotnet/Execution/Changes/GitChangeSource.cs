// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;
using System.Text;

using GoldBull.AgentDotNet.Execution.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Changes;

/// <summary>
/// Lists the changed files of a git work tree.
/// </summary>
/// <remarks>
/// <para>
/// Without a base ref the list holds the staged, unstaged and untracked changes. With a base ref it holds the
/// differences between that ref and the work tree as well, and the kind of a file is the one relative to the ref.
/// </para>
/// <para>
/// A program given by name is looked up in the folders of <c>PATH</c> only, never in the current folder, so that a
/// repository cannot supply its own <c>git</c>.
/// </para>
/// </remarks>
/// <param name="git">The name or the full path of the git program.</param>
public sealed class GitChangeSource(string git = "git")
{
	private const int MAX_ERROR_LENGTH = 500;

	/// <summary>
	/// Lists the changed files of the work tree that holds a folder.
	/// </summary>
	/// <param name="directory">A folder of the work tree.</param>
	/// <param name="baseRef">A commit, branch or tag to compare with, or <see langword="null"/> for the uncommitted changes only.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the changed files, or the reason git could not list them.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="directory"/> is blank.</exception>
	public async Task<GitChangeResult> ReadAsync(string directory, string? baseRef = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);

		// Git would read such a ref as an option.
		if (baseRef is not null && (string.IsNullOrWhiteSpace(baseRef) || baseRef.StartsWith('-')))
		{
			return GitChangeResult.NotRun($"'{baseRef}' is not a usable base ref.");
		}

		if (FindProgram(git) is not string program)
		{
			return GitChangeResult.NotRun($"The program '{git}' was not found.");
		}

		try
		{
			return await ListAsync(program, Path.GetFullPath(directory), baseRef, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is Win32Exception or IOException or UnauthorizedAccessException or FormatException or InvalidOperationException)
		{
			return GitChangeResult.NotRun(SecretRedactor.Redact(exception.Message));
		}
	}

	private static async Task<GitChangeResult> ListAsync(string program, string directory, string? baseRef, CancellationToken cancellationToken)
	{
		if (!Directory.Exists(directory))
		{
			return GitChangeResult.NotRun($"The folder '{directory}' does not exist.");
		}

		string folder = WorkspacePath.Resolve(directory, directory);

		// The root is built from the way up, not from --show-toplevel, which can spell the same folder differently.
		string[] answer = (await RunAsync(program, folder, ["rev-parse", "--is-inside-work-tree", "--show-cdup"], cancellationToken).ConfigureAwait(false))
			.Split('\n', StringSplitOptions.TrimEntries);
		if (answer[0] != "true")
		{
			return GitChangeResult.NotRun($"The folder '{directory}' is not inside a git work tree.");
		}

		string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Join(folder, answer.Length > 1 ? answer[1] : string.Empty)));

		Dictionary<string, ChangedFile> files = new(StringComparer.Ordinal);
		if (baseRef is not null)
		{
			string diff = await RunAsync(
				program,
				root,
				["diff", "--name-status", "-z", "-M", "--no-relative", "--end-of-options", baseRef, "--"],
				cancellationToken).ConfigureAwait(false);
			foreach (ChangedFile file in GitOutputParser.ParseDiff(diff))
			{
				files[file.Path] = file;
			}
		}

		HashSet<string> renamedFrom = [.. files.Values.Select(static file => file.PreviousPath).OfType<string>()];
		string status = await RunAsync(program, root, ["status", "--porcelain=v2", "-z", "--untracked-files=all", "--renames"], cancellationToken).ConfigureAwait(false);
		foreach (ChangedFile file in GitOutputParser.ParseStatus(status))
		{
			Add(files, renamedFrom, file);
		}

		ChangedFile[] changes =
		[
			.. files.Values
				.Select(file => file with { Path = ToFullPath(root, file.Path), PreviousPath = file.PreviousPath is null ? null : ToFullPath(root, file.PreviousPath) })
				.OrderBy(static file => file.Path, StringComparer.Ordinal),
		];
		return GitChangeResult.Listed(root, changes);
	}

	private static void Add(Dictionary<string, ChangedFile> files, HashSet<string> renamedFrom, ChangedFile file)
	{
		if (file.Kind == ChangeKind.Deleted && renamedFrom.Contains(file.Path))
		{
			return;
		}

		// A file removed from the index but left on disk is listed as deleted and as untracked; it is there.
		if (!files.TryGetValue(file.Path, out ChangedFile? listed) || (listed.Kind == ChangeKind.Deleted && file.Kind == ChangeKind.Untracked))
		{
			files[file.Path] = file;
		}
	}

	// An untracked repository inside the work tree is listed as a folder, with a trailing separator.
	private static string ToFullPath(string root, string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Join(root, path)));

	private static string? FindProgram(string name)
	{
		if (Path.IsPathFullyQualified(name))
		{
			return File.Exists(name) ? name : null;
		}

		string fileName = OperatingSystem.IsWindows() && !Path.HasExtension(name) ? name + ".exe" : name;
		return (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
			.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
			.Where(Path.IsPathFullyQualified)
			.Select(folder => Path.Join(folder, fileName))
			.FirstOrDefault(File.Exists);
	}

	private static async Task<string> RunAsync(string program, string directory, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
	{
		ProcessStartInfo start = new(program)
		{
			WorkingDirectory = directory,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8,
		};

		// A repository's configuration could name a program that git runs as its file system monitor.
		foreach (string argument in (string[])["--no-optional-locks", "-c", "core.fsmonitor=false", .. arguments])
		{
			start.ArgumentList.Add(argument);
		}

		// Set inside a git hook, these would point git at another repository than the one of the folder.
		start.Environment.Remove("GIT_DIR");
		start.Environment.Remove("GIT_WORK_TREE");

		using Process process = Process.Start(start) ?? throw new InvalidOperationException($"The program '{program}' did not start.");
		try
		{
			process.StandardInput.Close();
			Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
			Task<string> error = process.StandardError.ReadToEndAsync(cancellationToken);
			await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
			string text = await output.ConfigureAwait(false);
			string message = (await error.ConfigureAwait(false)).Trim();
			if (process.ExitCode != 0)
			{
				throw new InvalidOperationException($"git {arguments[0]} failed with exit code {process.ExitCode}: {message[..Math.Min(message.Length, MAX_ERROR_LENGTH)]}");
			}

			return text;
		}
		catch (OperationCanceledException)
		{
			process.Kill(true);
			throw;
		}
	}
}
