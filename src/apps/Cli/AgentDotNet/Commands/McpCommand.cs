// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

using ModelContextProtocol.Server;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Serves the tools of the workspace to an MCP client on the standard input and output.
/// </summary>
internal sealed class McpCommand : AsyncCommand<McpSettings>
{
	/// <inheritdoc/>
	public override async Task<int> ExecuteAsync(CommandContext context, McpSettings settings, CancellationToken cancellationToken)
	{
		McpToolSettings toolSettings = new()
		{
			Directory = Path.GetFullPath(settings.Directory ?? Environment.CurrentDirectory),
			SolutionPath = settings.Solution,
			StateFolder = settings.StateFolder,
			Limits = new AggregationLimits { MaxGroups = settings.MaxDiagnostics },
			Execution = new ExecutionSettings
			{
				CommandPrefix = settings.Prefix ?? [],
				MaxParallelism = settings.MaxParallelism,
				MaxParallelProjects = settings.ParallelProjects,
				Configuration = settings.Configuration,
				ExcludedTraits = settings.ExcludedTraits ?? [],
				// Standard output carries the protocol.
				Notice = static message => Console.Error.WriteLine("agentdotnet: " + message),
			},
		};

		using ILoggerFactory loggerFactory = LoggerFactory.Create(static logging => logging
			.SetMinimumLevel(LogLevel.Warning)
			.AddConsole(static console => console.LogToStandardErrorThreshold = LogLevel.Trace));
		StdioServerTransport transport = new("agentdotnet", loggerFactory);
		await using ConfiguredAsyncDisposable transportScope = transport.ConfigureAwait(false);

		// The transport holds its own stream of standard output, so what else writes to the console goes to standard error.
		Console.SetOut(Console.Error);
		await McpToolServer.RunAsync(toolSettings, transport, loggerFactory, cancellationToken).ConfigureAwait(false);

		return ToolExitCodes.CLEAN;
	}
}
