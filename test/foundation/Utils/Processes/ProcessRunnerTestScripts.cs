// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Utils.Processes;

/// <summary>
/// Runs one test script with the shell of the platform: <c>/bin/sh</c>, or Windows PowerShell. Each test gives both forms.
/// </summary>
internal sealed class ProcessRunnerTestScripts : IDisposable
{
	// Before its first command from a module, Windows PowerShell can read every installed module, which takes longer than a
	// timeout of these tests on a machine with many of them. A stop that comes meanwhile opens its debugger.
	private const string ONLY_BUILT_IN_MODULES = "$env:PSModulePath = \"$PSHOME\\Modules\"\r\n";

	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(20);
	// Generous, so that a loaded machine does not fail a test; it costs nothing when the awaited thing happens.
	private static readonly TimeSpan _pollDeadline = TimeSpan.FromSeconds(60);

	/// <summary>Gets the directory of the test.</summary>
	/// <value>The directory.</value>
	public string Directory { get; } = System.IO.Directory.CreateTempSubdirectory("process-runner-").FullName;

	/// <summary>Creates the request that runs a script.</summary>
	/// <param name="shell">The script for <c>/bin/sh</c>.</param>
	/// <param name="powerShell">The script for Windows PowerShell.</param>
	/// <param name="arguments">The arguments of the script.</param>
	/// <param name="environment">Variables beyond the ones the shell needs.</param>
	/// <param name="timeout">How long the script may run.</param>
	/// <param name="maxOutputLength">The output limit.</param>
	/// <param name="standardInput">The input.</param>
	/// <param name="target">The stream for the standard output.</param>
	/// <param name="maxTargetBytes">The limit of that stream.</param>
	/// <param name="workingDirectory">The working directory.</param>
	/// <param name="stopGracePeriod">How long the script gets to stop by itself.</param>
	/// <returns>The request.</returns>
	public ProcessRunRequest Script(
		string shell,
		string powerShell,
		IEnumerable<string>? arguments = null,
		IReadOnlyDictionary<string, string>? environment = null,
		TimeSpan? timeout = null,
		int maxOutputLength = 65_536,
		string? standardInput = null,
		Stream? target = null,
		long maxTargetBytes = 16_777_216,
		string? workingDirectory = null,
		TimeSpan stopGracePeriod = default)
	{
		bool windows = OperatingSystem.IsWindows();
		string path = Path.Combine(Directory, windows ? "script.ps1" : "script.sh");
		File.WriteAllText(path, windows ? ONLY_BUILT_IN_MODULES + powerShell : shell.ReplaceLineEndings("\n"));

		Dictionary<string, string> variables = new(Environment(), StringComparer.Ordinal);
		foreach (KeyValuePair<string, string> variable in environment ?? new Dictionary<string, string>())
		{
			variables[variable.Key] = variable.Value;
		}

		string[] prefix = windows ? ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", path] : [path];
		return new ProcessRunRequest
		{
			FileName = windows ? PowerShell : "/bin/sh",
			Arguments = [.. prefix, .. arguments ?? []],
			Environment = variables,
			Timeout = timeout ?? TimeSpan.FromMinutes(1),
			MaxOutputLength = maxOutputLength,
			StandardInput = standardInput,
			StandardOutputTarget = target,
			MaxStandardOutputBytes = maxTargetBytes,
			WorkingDirectory = workingDirectory,
			StopGracePeriod = stopGracePeriod,
		};
	}

	/// <summary>Waits until a script has written a file, and reads the process identifiers in it.</summary>
	/// <param name="path">The file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the identifiers.</returns>
	public static async Task<int[]> ReadProcessIdsAsync(string path, CancellationToken cancellationToken)
	{
		long started = Stopwatch.GetTimestamp();
		while (!File.Exists(path))
		{
			Assert.True(Stopwatch.GetElapsedTime(started) < _pollDeadline, "The script did not start.");
			await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
		}

		string text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
		return [.. text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(static id => int.Parse(id, System.Globalization.CultureInfo.InvariantCulture))];
	}

	/// <summary>Fails unless every process ends soon.</summary>
	/// <param name="processIds">The processes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when all have ended.</returns>
	public static async Task AssertEndedAsync(int[] processIds, CancellationToken cancellationToken)
	{
		long started = Stopwatch.GetTimestamp();
		while (processIds.Any(IsRunning))
		{
			Assert.True(Stopwatch.GetElapsedTime(started) < _pollDeadline, "A process is still running.");
			await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Ends a process that a test left running on purpose.</summary>
	/// <param name="processId">The process.</param>
	public static void Stop(int processId)
	{
		try
		{
			using Process process = Process.GetProcessById(processId);
			process.Kill();
		}
		catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
		{
			// It has ended already.
		}
	}

	/// <inheritdoc/>
	public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);

	internal static string PowerShell
		=> Path.Combine(System.Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

	internal static Dictionary<string, string> Environment()
	{
		if (!OperatingSystem.IsWindows())
		{
			return new Dictionary<string, string> { ["PATH"] = "/usr/bin:/bin" };
		}

		Dictionary<string, string> variables = [];
		// Without a profile folder Windows PowerShell cannot keep its cache of modules, and it can then take more than a minute
		// to start on a machine that has many of them.
		foreach (string name in (string[])["SystemRoot", "PATH", "TEMP", "USERPROFILE", "LOCALAPPDATA"])
		{
			variables[name] = System.Environment.GetEnvironmentVariable(name) ?? string.Empty;
		}

		return variables;
	}

	// A killed process that nobody has collected yet still has an entry, in state Z.
	private static bool IsRunning(int processId)
	{
		if (OperatingSystem.IsLinux())
		{
			try
			{
				string status = File.ReadAllText($"/proc/{processId}/stat");
				return status[status.LastIndexOf(')') + 2] is not ('Z' or 'X');
			}
			catch (IOException)
			{
				return false;
			}
		}

		try
		{
			using Process process = Process.GetProcessById(processId);
			return !process.HasExited;
		}
		catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
		{
			return false;
		}
	}
}
