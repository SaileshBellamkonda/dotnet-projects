// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;
using System.Text.Json;

namespace GoldBull.AgentDotNet.Mcp;

/// <summary>
/// The tools of the server, which hand each call to the service of the matching command.
/// </summary>
/// <remarks>
/// Calls run one after the other, because builds of one workspace write the same files.
/// </remarks>
internal sealed class WorkspaceTools(McpToolSettings settings, CheckService checkService, AffectedTestService affectedTestService) : IDisposable
{
	private readonly SemaphoreSlim _gate = new(1, 1);

	/// <summary>
	/// Checks the change of the workspace.
	/// </summary>
	/// <param name="baseRef">The commit, branch or tag to compare with.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report as JSON.</returns>
	public async Task<string> CheckAsync(
		[Description("Also check what changed since this commit, branch or tag. Without it, only what is not committed.")] string? baseRef = null,
		CancellationToken cancellationToken = default)
	{
		CheckRequest request = new()
		{
			Directory = settings.Directory,
			SolutionPath = settings.SolutionPath,
			BaseRef = baseRef,
			StateFolder = settings.StateFolder,
			Settings = settings.Execution,
			Limits = settings.Limits,
		};

		await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			CheckReport report = await checkService.CheckAsync(request, cancellationToken).ConfigureAwait(false);
			return JsonSerializer.Serialize(report, McpJsonContext.Default.CheckReport);
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <summary>
	/// Selects and runs the tests that the change of the workspace affects.
	/// </summary>
	/// <param name="baseRef">The commit, branch or tag to compare with.</param>
	/// <param name="listOnly">Whether the tests are only selected.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report as JSON.</returns>
	public async Task<string> AffectedTestsAsync(
		[Description("Also count what changed since this commit, branch or tag. Without it, only what is not committed.")] string? baseRef = null,
		[Description("Only list the selected test projects with their reasons and run no test.")] bool listOnly = false,
		CancellationToken cancellationToken = default)
	{
		AffectedTestRequest request = new()
		{
			Directory = settings.Directory,
			SolutionPath = settings.SolutionPath,
			BaseRef = baseRef,
			StateFolder = settings.StateFolder,
			Settings = settings.Execution,
			Limits = settings.Limits,
			ListOnly = listOnly,
		};

		await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			AffectedTestReport report = await affectedTestService.RunAsync(request, cancellationToken).ConfigureAwait(false);
			return JsonSerializer.Serialize(report, McpJsonContext.Default.AffectedTestReport);
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <inheritdoc/>
	public void Dispose() => _gate.Dispose();
}
