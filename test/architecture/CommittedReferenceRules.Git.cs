// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;

namespace GoldBull.Architecture;

internal static partial class CommittedReferenceRules
{
	/// <summary>
	/// Lists the files git tracks and decides which of them can be scanned. Runs <c>git ls-files -z --eol</c> in the
	/// repository root, so only tracked files are ever considered.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <returns>
	/// Every tracked path, plus the subset worth scanning: files whose working-tree copy git classifies as text and that are
	/// at most 2 MiB. Binary files, symbolic links, files missing from the working tree and oversized files are not scanned.
	/// </returns>
	/// <remarks>
	/// The classification uses the working-tree side of the <c>--eol</c> output, because that describes the bytes that are
	/// read. The index side reports <c>none</c> both for an empty file and for an intent-to-add entry, which must be scanned.
	/// </remarks>
	/// <exception cref="InvalidOperationException">git exited with a non-zero code.</exception>
	/// <exception cref="TimeoutException">git did not finish in time and was killed.</exception>
	public static TrackedFiles GetTrackedFiles(string repositoryRoot)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

		string output = RunGit(repositoryRoot, "ls-files", "-z", "--eol");
		List<string> all = [];
		List<string> scannable = [];

		foreach (string entry in output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
		{
			int tab = entry.IndexOf('\t', StringComparison.Ordinal);
			if (tab < 0)
			{
				continue;
			}

			string path = entry[(tab + 1)..];
			all.Add(path);

			if (IsScannable(entry[..tab], Path.Combine(repositoryRoot, path.Replace('/', Path.DirectorySeparatorChar))))
			{
				scannable.Add(path);
			}
		}

		return new TrackedFiles(new TrackedPaths(all, path => ReadIfPresent(repositoryRoot, path)), [.. scannable]);
	}

	/// <summary>
	/// Scans every tracked text file in the repository.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <returns>The findings in file order, then line order; empty when the tree is clean.</returns>
	public static IReadOnlyList<CommittedReferenceViolation> FindViolations(string repositoryRoot)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

		TrackedFiles tracked = GetTrackedFiles(repositoryRoot);
		List<CommittedReferenceViolation> violations = [];

		foreach (string path in tracked.Scannable)
		{
			string text = File.ReadAllText(Path.Combine(repositoryRoot, path.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);
			violations.AddRange(Scan(path, text, tracked.Paths));
		}

		return violations;
	}

	private static bool IsScannable(string classification, string fullPath)
	{
		string[] fields = classification.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		string index = FieldValue(fields, "i/");
		string workingTree = FieldValue(fields, "w/");

		if (workingTree.Length == 0 || index == "-text" || workingTree == "-text")
		{
			return false;
		}

		FileInfo file = new(fullPath);

		return file.Exists && file.LinkTarget is null && file.Length <= MAX_SCANNED_FILE_BYTES;
	}

	private static string FieldValue(string[] fields, string prefix) =>
		fields.FirstOrDefault(field => field.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..] ?? string.Empty;

	/// <summary>
	/// Runs <c>git</c> in a directory and returns its standard output. The wait is bounded: git is killed if it does not
	/// finish within two minutes.
	/// </summary>
	/// <param name="workingDirectory">The directory git runs in; it decides which repository is read.</param>
	/// <param name="arguments">The git arguments, passed as separate arguments and never through a shell.</param>
	/// <returns>The standard output, decoded as UTF-8.</returns>
	/// <remarks>
	/// The variables that redirect git to another repository (<c>GIT_DIR</c>, <c>GIT_INDEX_FILE</c>, <c>GIT_WORK_TREE</c>,
	/// <c>GIT_PREFIX</c>) are removed from the child environment, so a test run from inside a git hook still reads the
	/// repository that contains <paramref name="workingDirectory"/>.
	/// </remarks>
	/// <exception cref="InvalidOperationException">git exited with a non-zero code.</exception>
	/// <exception cref="TimeoutException">git did not finish in time and was killed.</exception>
	public static string RunGit(string workingDirectory, params string[] arguments)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
		ArgumentNullException.ThrowIfNull(arguments);

		ProcessStartInfo startInfo = new("git")
		{
			WorkingDirectory = workingDirectory,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8,
			UseShellExecute = false,
			CreateNoWindow = true,
		};

		foreach (string argument in arguments)
		{
			startInfo.ArgumentList.Add(argument);
		}

		foreach (string variable in _repositoryRedirectingVariables)
		{
			startInfo.Environment.Remove(variable);
		}

		StringBuilder errors = new();
		using Process process = new() { StartInfo = startInfo };
		process.ErrorDataReceived += (_, e) =>
		{
			if (e.Data is not null)
			{
				errors.AppendLine(e.Data);
			}
		};

		process.Start();
		process.BeginErrorReadLine();

		using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(GIT_TIMEOUT_SECONDS));
		using CancellationTokenRegistration killOnTimeout = timeout.Token.Register(static state => KillQuietly((Process)state!), process);

		// Standard output is drained to the end before waiting, so a listing larger than the pipe buffer cannot deadlock
		// git; the kill registration bounds the wait by closing the pipe if git never finishes.
		string output = process.StandardOutput.ReadToEnd();
		process.WaitForExit();

		if (timeout.IsCancellationRequested)
		{
			throw new TimeoutException($"git {string.Join(' ', arguments)} did not finish within {GIT_TIMEOUT_SECONDS} seconds.");
		}

		return process.ExitCode == 0
			? output
			: throw new InvalidOperationException($"git {string.Join(' ', arguments)} exited with code {process.ExitCode}: {errors}");
	}

	private static void KillQuietly(Process process)
	{
		try
		{
			process.Kill(entireProcessTree: true);
		}
		catch (InvalidOperationException)
		{
			// The process already exited.
		}
	}
}
