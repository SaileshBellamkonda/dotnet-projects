// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

namespace GoldBull.AgentDotNet.Mcp;

/// <summary>
/// The tools of the server, which hand each call to the service of the matching command.
/// </summary>
/// <remarks>
/// Calls run one after the other, because builds of one workspace write the same files. Every result goes through
/// <see cref="ToolResults"/>, which caps it and removes secrets.
/// </remarks>
internal sealed class WorkspaceTools(McpToolSettings settings, CheckService checkService, AffectedTestService affectedTestService, VerifyService verifyService) : IDisposable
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
			return ToolResults.ToJson(report, McpJsonContext.Default.CheckReport);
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
			(AffectedTestReport capped, int omittedSelected, int omittedResults) = ResultCaps.Cap(report, settings.MaxResults);
			return ToolResults.ToJson(
				capped,
				McpJsonContext.Default.AffectedTestReport,
				("omittedSelected", omittedSelected),
				("omittedResults", omittedResults));
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <summary>
	/// Runs the property and concurrency tests and reports every failure with its replay.
	/// </summary>
	/// <param name="project">The only test project to run.</param>
	/// <param name="test">The only test method to run.</param>
	/// <param name="seed">The CsCheck seed to replay.</param>
	/// <param name="trace">The Coyote trace to replay.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report as JSON.</returns>
	public async Task<string> VerifyAsync(
		[Description("The test project file inside the workspace. Without it, the affected test projects run.")] string? project = null,
		[Description("The only test to run, by class and method, such as Namespace.Class.Method.")] string? test = null,
		[Description("A CsCheck seed to replay; needs project and test.")] string? seed = null,
		[Description("A Coyote trace file inside the workspace to replay; needs project and test.")] string? trace = null,
		CancellationToken cancellationToken = default)
	{
		VerifyRequest request = new()
		{
			Directory = settings.Directory,
			SolutionPath = settings.SolutionPath,
			ProjectPath = project,
			Test = test,
			Seed = seed,
			TracePath = trace,
			StateFolder = settings.StateFolder,
			Settings = settings.Execution,
		};

		await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			VerifyReport report = await verifyService.RunAsync(request, cancellationToken).ConfigureAwait(false);
			(VerifyReport capped, int omittedProjects) = ResultCaps.Cap(report, settings.MaxResults);
			return ToolResults.ToJson(capped, McpJsonContext.Default.VerifyReport, ("omittedProjects", omittedProjects));
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <summary>
	/// Lists what uses a symbol and which test projects reach it.
	/// </summary>
	/// <param name="symbol">The name of the symbol.</param>
	/// <param name="id">The id that picks the symbol.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report as JSON.</returns>
	public async Task<string> ImpactAsync(
		[Description("The type or member, by name or qualified name, such as Order.Total.")] string symbol,
		[Description("The id of one candidate of an ambiguous answer; the name is then not looked up.")] string? id = null,
		CancellationToken cancellationToken = default)
	{
		await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			ImpactReport report = await AnalyzeImpactAsync(symbol, string.IsNullOrWhiteSpace(id) ? null : id, cancellationToken).ConfigureAwait(false);
			return ToolResults.ToJson(report, McpJsonContext.Default.ImpactReport);
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <inheritdoc/>
	public void Dispose() => _gate.Dispose();

	private async Task<ImpactReport> AnalyzeImpactAsync(string symbol, string? id, CancellationToken cancellationToken)
	{
		if (id is null && string.IsNullOrWhiteSpace(symbol))
		{
			return new ImpactReport { Status = ImpactStatus.NotRun, Detail = "Name a symbol." };
		}

		WorkspaceSolution found = await WorkspaceSolution.FindAsync(settings.Directory, settings.SolutionPath, cancellationToken).ConfigureAwait(false);
		if (found is not { Root: { } root, Solution: { } solution })
		{
			return new ImpactReport { Status = ImpactStatus.NotRun, Detail = found.Problem, WorkspaceRoot = found.Root };
		}

		ImpactRequest request = new()
		{
			Root = root,
			Solution = solution,
			Name = symbol,
			Id = id,
			Configuration = settings.Execution.Configuration,
			MaxResults = settings.MaxResults,
		};
		try
		{
			return await ImpactService.AnalyzeAsync(request, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
		{
			return new ImpactReport { Status = ImpactStatus.NotRun, Detail = exception.Message, WorkspaceRoot = root };
		}
	}
}
