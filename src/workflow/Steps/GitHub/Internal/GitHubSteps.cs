// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>Runs the steps of <see cref="IGitHubSteps"/>.</summary>
/// <param name="client">Sends the requests.</param>
/// <param name="identities">Says who a connection is, for the search of an idempotency key.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
internal sealed partial class GitHubSteps(GitHubClient client, GitHubIdentities identities, IMeterFactory? meterFactory) : IGitHubSteps
{
	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	internal GitHubClient Client { get; } = client;

	internal GitHubIdentities Identities { get; } = identities;

	/// <inheritdoc />
	public Task<GitHubCreatePullRequestResultV1> CreatePullRequestV1Async(
		GitHubCreatePullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubGetPullRequestResultV1> GetPullRequestV1Async(
		GitHubGetPullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubGetFileResultV1> GetFileV1Async(
		GitHubGetFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubPutFileResultV1> PutFileV1Async(
		GitHubPutFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubDispatchWorkflowResultV1> DispatchWorkflowV1Async(
		GitHubDispatchWorkflowRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubGetWorkflowRunResultV1> GetWorkflowRunV1Async(
		GitHubGetWorkflowRunRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	private async Task<TResult> RunAsync<TResult>(GitHubCall call, string counter, Func<Task<TResult>> run, CancellationToken cancellationToken)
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
