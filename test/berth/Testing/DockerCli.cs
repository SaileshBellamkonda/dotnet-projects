// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Testing;

using System;
using System.Diagnostics.CodeAnalysis;

[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The expected value is in lower case.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The copied helper leaves the process to the finalizer.")]
[PublicAPI]
public static class DockerCli
{
	/// <summary>
	/// The distribution that the <c>wsl</c> runtime makes; a test holds it to the library.
	/// </summary>
	public const string WslDistributionName = "berth-alpine-3.22.8";

	[PublicAPI]
	public enum DockerPlatform
	{
		/// <summary>
		/// Docker Linux engine.
		/// </summary>
		Linux,

		/// <summary>
		/// Docker Windows engine.
		/// </summary>
		Windows,
	}

	[PublicAPI]
	public enum DockerResource
	{
		/// <summary>
		/// Docker container resource.
		/// </summary>
		Container,

		/// <summary>
		/// Docker image resource.
		/// </summary>
		Image,

		/// <summary>
		/// Docker network resource.
		/// </summary>
		Network,

		/// <summary>
		/// Docker volume resource.
		/// </summary>
		Volume,
	}

	public static bool PlatformIsEnabled(DockerPlatform platform)
	{
		// wslc, wsl and nerdctl run Linux containers only, whatever engine the docker command of the host reaches.
		if (RuntimeUnderTest.IsWslc || RuntimeUnderTest.IsWsl || RuntimeUnderTest.IsNerdctl)
		{
			return DockerPlatform.Linux.Equals(platform);
		}

		var commandResult = new Command("docker", "version", "--format {{.Server.Os}}").Execute();
		return 0.Equals(commandResult.ExitCode) && commandResult.Stdout.Contains(platform.ToString(), StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Asks the runtime of the run whether it holds a resource.
	/// </summary>
	public static bool ResourceExists(DockerResource resource, string id)
	{
		var (executable, arguments) = CommandOfRuntime("inspect", "--type " + resource.ToString().ToLowerInvariant(), id);
		var commandResult = new Command(executable, arguments).Execute();
		return 0.Equals(commandResult.ExitCode);
	}

	/// <summary>
	/// Gets the command that reaches the engine of the runtime of the run: the engine of <c>wsl</c> is not the one the
	/// <c>docker</c> command of the host reaches.
	/// </summary>
	public static (string Executable, string[] Arguments) CommandOfRuntime(params string[] arguments)
	{
		if (RuntimeUnderTest.IsWsl)
		{
			return ("wsl.exe", ["--distribution", WslDistributionName, "--user", "root", "--exec", "/usr/bin/docker", .. arguments]);
		}

		if (RuntimeUnderTest.IsNerdctl)
		{
			return ("nerdctl", arguments);
		}

		return (RuntimeUnderTest.IsWslc ? "wslc" : "docker", arguments);
	}

	public static Uri GetCurrentEndpoint(string context = "")
	{
		var commandResult = new Command("docker", "context", "inspect", "--format {{.Endpoints.docker.Host}}", context).Execute();
		commandResult.ThrowIfExecutionFailed();
		return new Uri(commandResult.Stdout.Replace("npipe:////./", "npipe://./", StringComparison.Ordinal));
	}

	[PublicAPI]
	private sealed class Command
	{
		private readonly ProcessStartInfo _processStartInfo = new ProcessStartInfo();

		private readonly StringBuilder _stdout = new StringBuilder();

		private readonly StringBuilder _stderr = new StringBuilder();

		public Command(string executable, params string[] arguments)
		{
			_processStartInfo.FileName = executable;
			_processStartInfo.Arguments = string.Join(" ", arguments);
			_processStartInfo.RedirectStandardOutput = true;
			_processStartInfo.RedirectStandardError = true;
			_processStartInfo.UseShellExecute = false;
		}

		public CommandResult Execute()
		{
			DateTime startTime;

			DateTime exitTime;

			var process = new Process();
			process.StartInfo = _processStartInfo;
			process.OutputDataReceived += AppendStdout;
			process.ErrorDataReceived += AppendStderr;

			try
			{
				startTime = DateTime.UtcNow;
				process.Start();
				process.BeginOutputReadLine();
				process.BeginErrorReadLine();
				process.WaitForExit();
			}
			finally
			{
				exitTime = DateTime.UtcNow;
				process.OutputDataReceived -= AppendStdout;
				process.ErrorDataReceived -= AppendStderr;
			}

			return new CommandResult(this, process.ExitCode, startTime, exitTime, _stdout.ToString(), _stderr.ToString());
		}

		private void AppendStdout(object sender, DataReceivedEventArgs e)
		{
			_stdout.Append(e.Data);
		}

		private void AppendStderr(object sender, DataReceivedEventArgs e)
		{
			_stderr.Append(e.Data);
		}

		public override string ToString()
		{
			return $"{_processStartInfo.FileName} {_processStartInfo.Arguments}";
		}
	}

	[PublicAPI]
	private sealed class CommandResult
	{
		public CommandResult(Command command, int exitCode, DateTime startTime, DateTime exitTime, string stdout, string stderr)
		{
			Command = command;
			ExitCode = exitCode;
			StartTime = startTime;
			ExitTime = exitTime;
			Stdout = stdout;
			Stderr = stderr;
		}

		public Command Command { get; }

		public int ExitCode { get; }

		public DateTime StartTime { get; }

		public DateTime ExitTime { get; }

		public string Stdout { get; }

		public string Stderr { get; }

		public void ThrowIfExecutionFailed()
		{
			if (!0.Equals(ExitCode))
			{
				throw new InvalidOperationException($"Executing '{Command}' failed: {Stderr}");
			}
		}
	}
}
