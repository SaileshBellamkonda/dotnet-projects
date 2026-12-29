// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>Runs the steps of <see cref="IAzureDevOpsSteps"/>.</summary>
/// <param name="client">Sends the requests.</param>
/// <param name="identities">Says who a connection is, for the search of an idempotency key.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
internal sealed partial class AzureDevOpsSteps(AzureDevOpsClient client, AzureDevOpsIdentities identities, IMeterFactory? meterFactory)
	: IAzureDevOpsSteps
{
	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	internal AzureDevOpsClient Client { get; } = client;

	internal AzureDevOpsIdentities Identities { get; } = identities;

	/// <inheritdoc />
	public Task<AzureDevOpsCreatePullRequestResultV1> CreatePullRequestV1Async(
		AzureDevOpsCreatePullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsGetPullRequestResultV1> GetPullRequestV1Async(
		AzureDevOpsGetPullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsAddPullRequestThreadResultV1> AddPullRequestThreadV1Async(
		AzureDevOpsAddPullRequestThreadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsGetFileResultV1> GetFileV1Async(
		AzureDevOpsGetFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsPushFileResultV1> PushFileV1Async(
		AzureDevOpsPushFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsRunPipelineResultV1> RunPipelineV1Async(
		AzureDevOpsRunPipelineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsGetPipelineRunResultV1> GetPipelineRunV1Async(
		AzureDevOpsGetPipelineRunRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	private async Task<TResult> RunAsync<TResult>(
		AzureDevOpsCall call, string counter, Func<Task<TResult>> run, CancellationToken cancellationToken)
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
