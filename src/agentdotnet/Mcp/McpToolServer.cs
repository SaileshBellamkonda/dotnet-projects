// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using Microsoft.Extensions.Logging;

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GoldBull.AgentDotNet.Mcp;

/// <summary>
/// Serves the build and test services of a workspace as Model Context Protocol tools.
/// </summary>
/// <remarks>
/// <para>
/// A build and a test run the code of the repository, and so does loading it for an impact question or a refactoring, so serve only a
/// repository you trust.
/// </para>
/// <para>
/// The application must have registered an MSBuild with <c>MSBuildLocator</c> before the first call of a tool.
/// </para>
/// </remarks>
public static class McpToolServer
{
	/// <summary>
	/// Serves the tools over a transport until the client closes it.
	/// </summary>
	/// <param name="settings">The workspace and how its builds and tests run.</param>
	/// <param name="transport">The transport of the protocol messages; the caller disposes it.</param>
	/// <param name="loggerFactory">Where the server logs, which must not be the stream of the transport.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the serving.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="settings"/> or <paramref name="transport"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <see cref="McpToolSettings.MaxResults"/> is not positive.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public static async Task RunAsync(McpToolSettings settings, ITransport transport, ILoggerFactory? loggerFactory = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(transport);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(settings.MaxResults);

		using WorkspaceTools tools = new(settings, new CheckService(), new AffectedTestService(), new VerifyService());
		McpServer server = McpServer.Create(transport, CreateOptions(tools), loggerFactory);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(false);
		await server.RunAsync(cancellationToken).ConfigureAwait(false);
	}

	private static McpServerOptions CreateOptions(WorkspaceTools tools) => new()
	{
		ServerInfo = new Implementation
		{
			Name = "agentdotnet",
			Version = typeof(McpToolServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown",
		},
		ToolCollection =
		[
			McpServerTool.Create(tools.CheckAsync, new McpServerToolCreateOptions
			{
				Name = "check",
				Description = "Builds the projects that the change of the workspace reaches and returns their diagnostics as JSON. Runs dotnet build, which executes code of the repository.",
			}),
			McpServerTool.Create(tools.AffectedTestsAsync, new McpServerToolCreateOptions
			{
				Name = "affected_tests",
				Description = "Selects the test projects that the change of the workspace affects, or takes the named one, builds and runs them and returns the result as JSON. Runs dotnet restore, build and test, which execute code of the repository.",
			}),
			McpServerTool.Create(tools.VerifyAsync, new McpServerToolCreateOptions
			{
				Name = "verify",
				Description = "Runs the property and concurrency tests, of the affected test projects or of one, and returns every failure with its replay as JSON. Runs dotnet restore, build and test, which execute code of the repository.",
			}),
			McpServerTool.Create(tools.ImpactAsync, new McpServerToolCreateOptions
			{
				Name = "impact",
				Description = "Returns as JSON the members and projects that use a symbol and the test projects that reach them. Loads the solution, which evaluates and runs MSBuild targets of the repository.",
			}),
			McpServerTool.Create(tools.RenameAsync, new McpServerToolCreateOptions
			{
				Name = "rename",
				Description = "Returns as JSON a preview of renaming a type or member, and writes it only when called again with the previewId. Loads the solution, which evaluates and runs MSBuild targets of the repository.",
			}),
			McpServerTool.Create(tools.ChangeSignatureAsync, new McpServerToolCreateOptions
			{
				Name = "change_signature",
				Description = "Returns as JSON a preview of adding, removing or reordering the parameters of a method with every call, and writes it only when called again with the previewId. Loads the solution, which evaluates and runs MSBuild targets of the repository.",
			}),
		],
	};
}
