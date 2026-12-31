// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Script;

/// <summary>The Script step as a host registers it, with a few commands and one working root below a temporary folder.</summary>
internal sealed class ScriptStepsHost : IDisposable
{
	/// <summary>Writes each argument on its own line, then the marker file that <c>$0</c> names.</summary>
	private const string PRINT_AND_MARK = """printf '%s\n' "$@"; printf ran > "$0" """;

	private static readonly string[] _addedByCmd = ["COMSPEC=", "PATHEXT=", "PROMPT=", "SystemRoot="];

	private readonly DirectoryInfo _temporary = Directory.CreateTempSubdirectory("script-steps-");
	private readonly ServiceProvider _provider;

	public ScriptStepsHost(Action<ScriptStepOptions>? configure = null, Action<IServiceCollection>? register = null)
	{
		Root = Directory.CreateDirectory(Path.Join(_temporary.FullName, "work")).FullName;
		Outside = Directory.CreateDirectory(Path.Join(_temporary.FullName, "outside")).FullName;
		Marker = Path.Join(_temporary.FullName, "ran");

		string[] printAndMark = OperatingSystem.IsWindows() ? ["/d", "/c", WritePrintAndMarkBatch()] : ["-c", PRINT_AND_MARK, Marker];

		ServiceCollection services = [];
		services.Configure<ScriptStepOptions>(Microsoft.Extensions.Options.Options.DefaultName, options =>
		{
			options.AllowedWorkingRoots.Add(Root);

			// Takes no argument of a request
			// cmd.exe ends with code 1, and says nothing, when it is to write a file and SystemRoot is not set.
			if (OperatingSystem.IsWindows())
			{
				options.InheritedEnvironment.Add("SystemRoot");
			}

			options.Commands["fixed"] = Command(Shell, printAndMark);

			// Takes lower case words only
			ScriptCommandOptions words = Command(Shell, printAndMark);
			words.AllowArguments = true;
			words.ArgumentPattern = "[a-z]+";
			options.Commands["words"] = words;

			// Takes any script, so that a test can say what the program does
			ScriptCommandOptions shell = Command(Shell, OperatingSystem.IsWindows() ? ["/d", "/c"] : ["-c"]);
			shell.AllowArguments = true;
			shell.AllowStandardInput = true;
			options.Commands["shell"] = shell;

			// Prints the whole environment of the program
			ScriptCommandOptions environment = OperatingSystem.IsWindows() ? Command(Shell, "/d", "/c", "set") : Command("/usr/bin/env");
			environment.AllowedEnvironment.Add("GB_TEST_ALLOWED");
			options.Commands["environment"] = environment;

			configure?.Invoke(options);
		});
		register?.Invoke(services);
		new RecordingStepWorkerBuilder(services).AddScriptSteps();
		_provider = services.BuildServiceProvider();

		_ = _provider.GetRequiredService<IOptionsMonitor<ScriptStepOptions>>().Get(Microsoft.Extensions.Options.Options.DefaultName);
		Steps = _provider.GetRequiredService<IScriptSteps>();
	}

	/// <summary>Gets a program that exists on the platform; a refused request never starts it.</summary>
	public static string Shell { get; } = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : "/bin/sh";

	public IScriptSteps Steps { get; }

	/// <summary>Gets the allowed working root.</summary>
	public string Root { get; }

	/// <summary>Gets a folder that is in no working root.</summary>
	public string Outside { get; }

	/// <summary>Gets the file that the commands <c>fixed</c> and <c>words</c> write when they run.</summary>
	public string Marker { get; }

	public static ScriptCommandOptions Command(string fileName, params string[] fixedArguments)
	{
		ScriptCommandOptions command = new() { FileName = fileName };
		foreach (string argument in fixedArguments)
		{
			command.FixedArguments.Add(argument);
		}

		return command;
	}

	/// <summary>Gets the script of the command <c>shell</c> for the platform.</summary>
	public static string Script(string unix, string windows) => OperatingSystem.IsWindows() ? windows : unix;

	/// <summary>
	/// Gets the output of a program with the line ends of Unix. On Windows the variables that <c>cmd.exe</c> adds to an
	/// environment that lacks them are left out of what <c>set</c> prints.
	/// </summary>
	public static string Lines(string output)
		=> OperatingSystem.IsWindows()
			? string.Concat(output.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)
				.Where(static line => !_addedByCmd.Any(name => line.StartsWith(name, StringComparison.OrdinalIgnoreCase)))
				.Select(static line => line + "\n"))
			: output;

	public Task<ScriptRunResultV1> RunAsync(ScriptRunRequestV1 request)
		=> Steps.RunV1Async(request, TestContext.Current.CancellationToken);

	public Task<ScriptRunResultV1> RunAsync(string command, params string[] arguments)
		=> RunAsync(new ScriptRunRequestV1(command, arguments));

	public void Dispose()
	{
		_provider.Dispose();
		_temporary.Delete(recursive: true);
	}

	// Does on Windows what PRINT_AND_MARK does; the script stays outside the working root.
	private string WritePrintAndMarkBatch()
	{
		string batch = Path.Join(_temporary.FullName, "print.cmd");
		File.WriteAllText(
			batch,
			string.Join("\r\n", "@echo off", $"echo ran>\"{Marker}\"", ":next", "if \"%~1\"==\"\" exit /b 0", "echo %~1", "shift", "goto next", string.Empty));
		return batch;
	}
}
