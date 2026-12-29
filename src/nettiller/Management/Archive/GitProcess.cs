// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Starts <c>git</c> over one bare repository, cut off from the configuration, the environment and the hooks of the host and of the repository.
/// </summary>
/// <remarks>No message of an exception quotes an argument, a path or anything that <c>git</c> wrote.</remarks>
internal sealed class GitProcess
{
	// Each wins over the same setting of a configuration file.
	private static readonly string[] _settings =
	[
		"core.hooksPath=/dev/null",
		"core.fsmonitor=false",
		"core.attributesFile=/dev/null",
		"core.autocrlf=false",
		"core.safecrlf=false",
		"core.logAllRefUpdates=false",
		"core.fsync=all",
		"commit.gpgSign=false",
		"gc.auto=0",
		"maintenance.auto=false",
	];

	private static readonly TimeSpan _killPatience = TimeSpan.FromSeconds(5);

	private static string NullDevice => OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

	/// <summary>Gets the full path of the bare repository.</summary>
	public required string Repository { get; init; }

	/// <summary>Gets the empty directory that <c>git</c> is given as its home.</summary>
	public required string Home { get; init; }

	/// <summary>Gets the private index.</summary>
	public required string Index { get; init; }

	/// <summary>Gets what is called with the start information of every process just before it starts.</summary>
	public Action<ProcessStartInfo>? Starting { get; init; }

	/// <summary>Gets how long one process may run.</summary>
	public required TimeSpan Timeout { get; init; }

	/// <summary>Runs one <c>git</c> command.</summary>
	/// <param name="arguments">The command and its arguments. The first one is named in the message of a failure.</param>
	/// <param name="input">What is written to the standard input.</param>
	/// <param name="alsoAccept">An exit code besides zero that the caller reads as an answer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the exit code, the standard output and whether anything was written to the standard error.</returns>
	/// <exception cref="InvalidOperationException">Thrown when <c>git</c> cannot be started or fails.</exception>
	/// <exception cref="TimeoutException">Thrown when the process does not end within <see cref="Timeout"/>.</exception>
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed",
		Justification = "The tasks are awaited, or the process is killed, before the process is disposed; a task that a child of git keeps open only faults.")]
	public async Task<GitOutput> RunAsync(string[] arguments, ReadOnlyMemory<byte> input = default, int alsoAccept = 0, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		ProcessStartInfo start = CreateStartInfo(arguments);
		Starting?.Invoke(start);

		using Process process = Start(start);
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(Timeout);
		using MemoryStream output = new();
		Task<bool> error = DrainAsync(process.StandardError.BaseStream, limit.Token);
		Task all = Task.WhenAll(
			WriteAsync(process, input, limit.Token),
			process.StandardOutput.BaseStream.CopyToAsync(output, limit.Token),
			error,
			process.WaitForExitAsync(limit.Token));
		try
		{
			// A child of git can hold a pipe open, whose read does not observe the token.
			await all.WaitAsync(limit.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			Kill(process);
			await all.WaitAsync(_killPatience, CancellationToken.None).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			cancellationToken.ThrowIfCancellationRequested();
			throw new TimeoutException("A git process of the configuration archive did not end in time.");
		}
		catch (IOException)
		{
			Kill(process);
			throw new InvalidOperationException("The output of a git process of the configuration archive could not be read.");
		}

		return process.ExitCode == 0 || process.ExitCode == alsoAccept
			? new GitOutput(process.ExitCode, output.ToArray(), await error.ConfigureAwait(false))
			: throw new InvalidOperationException(
				string.Create(CultureInfo.InvariantCulture, $"git {arguments[0]} of the configuration archive ended with exit code {process.ExitCode}."));
	}

	// Only fully qualified directories of PATH, so that a git in the working or application directory is never started.
	private static string FindGit()
	{
		string file = OperatingSystem.IsWindows() ? "git.exe" : "git";
		foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
		{
			if (Path.IsPathFullyQualified(directory) && File.Exists(Path.Combine(directory, file)))
			{
				return Path.Combine(directory, file);
			}
		}

		throw new InvalidOperationException("The configuration archive needs git 2.28 or later, which is not on the PATH.");
	}

	private static Process Start(ProcessStartInfo start)
	{
		try
		{
			return Process.Start(start) ?? throw new InvalidOperationException("git could not be started for the configuration archive.");
		}
		catch (Win32Exception)
		{
			throw new InvalidOperationException("git could not be started for the configuration archive.");
		}
	}

	private static void Kill(Process process)
	{
		try
		{
			process.Kill(entireProcessTree: true);
		}
		catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or AggregateException)
		{
			// It has ended on its own, or a part of its tree has.
		}
	}

	private static async Task WriteAsync(Process process, ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
	{
		try
		{
			await process.StandardInput.BaseStream.WriteAsync(input, cancellationToken).ConfigureAwait(false);
			process.StandardInput.Close();
		}
		catch (IOException)
		{
			// git ended before it read everything; its exit code tells why.
		}
	}

	private static async Task<bool> DrainAsync(Stream stream, CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[1024];
		bool any = false;
		while (await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) > 0)
		{
			any = true;
		}

		return any;
	}

	private ProcessStartInfo CreateStartInfo(string[] arguments)
	{
		ProcessStartInfo start = new(FindGit())
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			WorkingDirectory = Path.GetDirectoryName(Repository),
		};
		start.ArgumentList.Add("--git-dir=" + Repository);
		start.ArgumentList.Add("--literal-pathspecs");
		foreach (string setting in _settings)
		{
			start.ArgumentList.Add("-c");
			start.ArgumentList.Add(setting);
		}

		foreach (string argument in arguments)
		{
			start.ArgumentList.Add(argument);
		}

		IsolateEnvironment(start.Environment);
		return start;
	}

	private void IsolateEnvironment(IDictionary<string, string?> environment)
	{
		foreach (string name in environment.Keys.Where(static name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray())
		{
			_ = environment.Remove(name);
		}

		environment["HOME"] = Home;
		environment["XDG_CONFIG_HOME"] = Home;
		if (OperatingSystem.IsWindows())
		{
			environment["USERPROFILE"] = Home;
		}

		environment["GIT_CONFIG_NOSYSTEM"] = "1";
		environment["GIT_CONFIG_GLOBAL"] = NullDevice;
		environment["GIT_ATTR_NOSYSTEM"] = "1";
		environment["GIT_TERMINAL_PROMPT"] = "0";
		environment["GIT_NO_REPLACE_OBJECTS"] = "1";
		environment["GIT_GRAFT_FILE"] = NullDevice;
		environment["GIT_DEFAULT_HASH"] = "sha1";
		environment["GIT_DEFAULT_REF_FORMAT"] = "files";
		environment["GIT_INDEX_FILE"] = Index;
		environment["GIT_AUTHOR_NAME"] = "NetTiller configuration archive";
		environment["GIT_AUTHOR_EMAIL"] = "archive@nettiller.invalid";
		environment["GIT_COMMITTER_NAME"] = "NetTiller configuration archive";
		environment["GIT_COMMITTER_EMAIL"] = "archive@nettiller.invalid";
	}
}
