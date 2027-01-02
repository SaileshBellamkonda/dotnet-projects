// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.Apps.Cli.AgentDotNet.Commands;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// Builds the command line of the tool and maps its failures to exit codes.
/// </summary>
internal static class ToolApplication
{
	private const int CANCELLED_EXIT_CODE = 130;

	/// <summary>
	/// Gets the version of the tool.
	/// </summary>
	/// <value>The informational version, which can end with build metadata.</value>
	public static string Version { get; } = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

	/// <summary>
	/// Runs the tool.
	/// </summary>
	/// <param name="args">The arguments of the process.</param>
	/// <param name="output">The stream of the results.</param>
	/// <param name="error">The stream of the messages about the tool.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code; see <see cref="ToolExitCodes"/>.</returns>
	public static Task<int> RunAsync(string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
		=> RunAsync(args, TextReader.Null, output, error, cancellationToken);

	/// <summary>
	/// Runs the tool with an input, which the <c>hook</c> commands read.
	/// </summary>
	/// <param name="args">The arguments of the process.</param>
	/// <param name="input">The standard input.</param>
	/// <param name="output">The stream of the results.</param>
	/// <param name="error">The stream of the messages about the tool.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code; see <see cref="ToolExitCodes"/>.</returns>
	public static async Task<int> RunAsync(string[] args, TextReader input, TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
	{
		MsBuildSetup.Register();
		CommandOutput commandOutput = new(output, error);

		// The empty builder: the tool runs in the folder of a project, whose appsettings.json is not meant for the tool.
		IHostCommandApplicationBuilder builder = HostCommandApp.CreateEmptyApplicationBuilder(args);
		builder.Services.AddSingleton(commandOutput);
		builder.Services.AddSingleton(input);
		builder.Services.AddSingleton<CheckService>();
		builder.Services.AddSingleton<AffectedTestService>();
		builder.Services.AddSingleton<VerifyService>();
		builder.Services.AddSingleton<ApiCheck>();
		builder.Services.AddSingleton<MutantCheck>();
		builder.Configure(config =>
		{
			config.SetApplicationName("agentdotnet");
			config.SetApplicationVersion(Version);
			config.UseStrictParsing();
			config.CancellationExitCode(CANCELLED_EXIT_CODE);
			// Claude Code reads exit code 2 of a hook as a block, so a hook with a wrong command line ends as not run.
			config.SetExceptionHandler((exception, _) =>
			{
				int exitCode = HandleFailure(exception, commandOutput);
				return exitCode == ToolExitCodes.USAGE_ERROR && args is ["hook", ..] ? ToolExitCodes.NOT_RUN : exitCode;
			});
			config.AddCommand<CheckCommand>("check").WithDescription("Builds the projects the change reaches and reports their diagnostics.");
			config.AddCommand<TestCommand>("test").WithDescription("Runs the tests that the change affects and says why each was selected.");
			config.AddCommand<VerifyCommand>("verify").WithDescription("Runs property and concurrency tests and says how to replay each failure.");
			config.AddCommand<ImpactCommand>("impact").WithDescription("Lists what references a symbol and which test projects reach it.");
			config.AddCommand<RenameCommand>("rename").WithDescription("Shows what renaming a type or member changes, and applies it on request.");
			config.AddCommand<ChangeSignatureCommand>("change-signature").WithDescription("Shows what new parameters of a method change, and applies it on request.");
			config.AddCommand<InitCommand>("init").WithDescription("Adds the analyzer reference and, on request, Claude Code files.");
			config.AddBranch("hook", static hook =>
			{
				hook.SetDescription("Commands that an agent runs as its hooks.");
				hook.AddCommand<HookCommand>("stop").WithDescription("Checks once when Claude Code stops, and blocks on findings.");
			});
			config.AddCommand<McpCommand>("mcp").WithDescription("Serves check, affected_tests, verify, impact, rename and change_signature to an MCP client on standard input and output.");
		});

		return await builder.Build().RunAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Reports a failure and gets the exit code that stands for it.
	/// </summary>
	/// <param name="exception">The failure.</param>
	/// <param name="output">Where the message goes.</param>
	/// <returns>The usage code for a wrong command line, 130 for a cancellation, otherwise the code of a run that could not run.</returns>
	public static int HandleFailure(Exception exception, CommandOutput output)
	{
		if (exception is OperationCanceledException)
		{
			return CANCELLED_EXIT_CODE;
		}

		output.WriteError(SecretRedactor.Redact(exception.Message));
		return exception is CommandAppException ? ToolExitCodes.USAGE_ERROR : ToolExitCodes.NOT_RUN;
	}
}
