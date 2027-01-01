// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Processes;

namespace GoldBull.AgentDotNet.Execution.Build;

/// <summary>
/// A script that stands in for a command prefix, written for the shell of the platform.
/// </summary>
internal sealed class FakeProgram : IDisposable
{
	public FakeProgram()
		=> Folder = Directory.CreateTempSubdirectory("agentdotnet-run-").FullName;

	public string Folder { get; }

	public string Log => File("run.log");

	public string File(string name) => Path.Join(Folder, name);

	// The shell and the script, in front of "dotnet" and its arguments.
	public IReadOnlyList<string> Write(string shell, string batch)
	{
		bool windows = OperatingSystem.IsWindows();
		string script = File(windows ? "fake.cmd" : "fake.sh");
		System.IO.File.WriteAllText(script, windows ? "@echo off\r\n" + batch.ReplaceLineEndings("\r\n") : shell.ReplaceLineEndings("\n"));
		return windows ? [Environment.GetEnvironmentVariable("ComSpec")!, "/d", "/c", script] : ["/bin/sh", script];
	}

	public ProcessRunner Runner(string shell, string batch, int? maxParallelism = null)
		=> new(new ExecutionSettings { CommandPrefix = Write(shell, batch), MaxParallelism = maxParallelism });

	public void Dispose()
	{
		// A process that outlives its run can still hold the folder on Windows.
		try
		{
			Directory.Delete(Folder, true);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}
}
