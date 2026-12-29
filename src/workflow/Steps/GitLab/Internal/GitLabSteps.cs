// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>Runs the steps of <see cref="IGitLabSteps"/>.</summary>
/// <param name="client">Sends the requests.</param>
/// <param name="identities">Says who a connection is, for the search of an idempotency key.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
internal sealed partial class GitLabSteps(GitLabClient client, GitLabIdentities identities, IMeterFactory? meterFactory) : IGitLabSteps
{
	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	internal GitLabClient Client { get; } = client;

	internal GitLabIdentities Identities { get; } = identities;

	/// <inheritdoc />
	public Task<GitLabCreateMergeRequestResultV1> CreateMergeRequestV1Async(
		GitLabCreateMergeRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabGetMergeRequestResultV1> GetMergeRequestV1Async(
		GitLabGetMergeRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabGetFileResultV1> GetFileV1Async(
		GitLabGetFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabCommitFileResultV1> CommitFileV1Async(
		GitLabCommitFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabRunPipelineResultV1> RunPipelineV1Async(
		GitLabRunPipelineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabGetPipelineResultV1> GetPipelineV1Async(
		GitLabGetPipelineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	private async Task<TResult> RunAsync<TResult>(GitLabCall call, string counter, Func<Task<TResult>> run, CancellationToken cancellationToken)
	{
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>(counter + ".active");
		_meter.CreateCounter<long>(counter + ".runs").Add(1);
		active.Add(1);
		try
		{
			return await run().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>(counter + ".failures").Add(1);
			if (exception is StepFailureException)
			{
				throw;
			}

			// These are written here or by the connection and quote nothing of the service; of any other only the type goes on.
			throw exception is ConnectionException or ArgumentException or InvalidOperationException
				? new StepFailureException(exception.Message, exception)
				: new StepFailureException($"{call.Step} failed with {exception.GetType().Name}.", (FailureDetails?)null);
		}
		finally
		{
			active.Add(-1);
		}
	}
}
