// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>
/// Starts the converter application as a process (<c>dotnet</c> and the path of the program assembly, arguments as an argument
/// list, never through a shell) and captures its exit code and the bytes of standard output and standard error.
/// </summary>
internal static class ConverterProbe
{
	private const string PROGRAM_ASSEMBLY_FILE = "GoldBull.Apps.Cli.TextExtract.dll";

	private const int DEFAULT_TIMEOUT_SECONDS = 120;

	/// <summary>Runs the converter and waits for it to end.</summary>
	/// <param name="arguments">The command-line arguments, one list element per argument (the command word included).</param>
	/// <param name="workingDirectory">The working directory of the process, or <see langword="null"/> for the test output directory.</param>
	/// <param name="timeout">How long to wait before the process tree is killed and the test fails, or <see langword="null"/> for two minutes.</param>
	/// <returns>The exit code and the captured bytes.</returns>
	internal static ProbeResult Run(IReadOnlyList<string> arguments, string? workingDirectory = null, TimeSpan? timeout = null)
	{
		ArgumentNullException.ThrowIfNull(arguments);

		string assemblyPath = Path.Combine(AppContext.BaseDirectory, PROGRAM_ASSEMBLY_FILE);
		if (!File.Exists(assemblyPath))
		{
			Assert.Fail($"The converter assembly was not copied next to the tests: '{assemblyPath}' does not exist.");
		}

		ProcessStartInfo startInfo = new()
		{
			FileName = HostPath(),
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			WorkingDirectory = workingDirectory ?? AppContext.BaseDirectory,
		};
		startInfo.ArgumentList.Add(assemblyPath);
		foreach (string argument in arguments)
		{
			startInfo.ArgumentList.Add(argument);
		}

		startInfo.Environment["DOTNET_NOLOGO"] = "1";
		startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";

		using Process process = new() { StartInfo = startInfo };
		using MemoryStream standardOutput = new();
		using MemoryStream standardError = new();

		process.Start();
		process.StandardInput.Close();

		Thread outputReader = new(() => process.StandardOutput.BaseStream.CopyTo(standardOutput)) { IsBackground = true };
		Thread errorReader = new(() => process.StandardError.BaseStream.CopyTo(standardError)) { IsBackground = true };
		outputReader.Start();
		errorReader.Start();

		TimeSpan limit = timeout ?? TimeSpan.FromSeconds(DEFAULT_TIMEOUT_SECONDS);
		bool exited = process.WaitForExit(limit);
		if (!exited)
		{
			process.Kill(entireProcessTree: true);
			process.WaitForExit();
		}

		outputReader.Join();
		errorReader.Join();

		if (!exited)
		{
			Assert.Fail($"The converter did not end within {limit.TotalSeconds:F0} seconds; arguments: {string.Join(' ', arguments)}");
		}

		return new ProbeResult(process.ExitCode, standardOutput.ToArray(), standardError.ToArray());
	}

	/// <summary>Finds the <c>dotnet</c> host: the muxer next to the running shared runtime, then <c>DOTNET_HOST_PATH</c>, then the search path.</summary>
	/// <returns>The file name or path to start.</returns>
	private static string HostPath()
	{
		string muxer = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";

		// <root>/shared/Microsoft.NETCore.App/<version>/System.Private.CoreLib.dll -> <root>/dotnet
		string? directory = Path.GetDirectoryName(typeof(object).Assembly.Location);
		for (int level = 0; level < 3 && directory is not null; level++)
		{
			directory = Path.GetDirectoryName(directory);
		}

		if (directory is not null)
		{
			string candidate = Path.Combine(directory, muxer);
			if (File.Exists(candidate))
			{
				return candidate;
			}
		}

		string? fromEnvironment = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
		if (!string.IsNullOrEmpty(fromEnvironment) && File.Exists(fromEnvironment))
		{
			return fromEnvironment;
		}

		return muxer;
	}
}
