// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>The implementation of <see cref="IFtpSteps"/> over a connection of type <c>ftp</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the server says.</param>
/// <param name="connector">Opens the signed-in session.</param>
/// <param name="options">The limits and the allowed folders of this registration.</param>
/// <param name="logger">Receives the failures.</param>
/// <param name="meterFactory">The meter factory of the host.</param>
internal sealed partial class FtpSteps(
	IConnectionSource connections, IConnectionRedactor redactor, FtpConnector connector, FtpStepOptions options,
	ILogger<FtpSteps>? logger, IMeterFactory? meterFactory) : IFtpSteps
{
	private readonly Counter<long> _runs = MeterOf(meterFactory).CreateCounter<long>("step.ftp.runs");
	private readonly Counter<long> _failures = MeterOf(meterFactory).CreateCounter<long>("step.ftp.failures");
	private readonly Histogram<long> _bytes = MeterOf(meterFactory).CreateHistogram<long>("step.ftp.bytes", "By");

	/// <inheritdoc/>
	public Task<FtpListResultV1> ListV1Async(FtpListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FtpExistsResultV1> ExistsV1Async(FtpExistsRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FtpMoveResultV1> MoveV1Async(FtpMoveRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FtpDeleteResultV1> DeleteV1Async(FtpDeleteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FtpCreateDirectoryResultV1> CreateDirectoryV1Async(
		FtpCreateDirectoryRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	// Checks the request, looks the connection up, signs in and does the work; every failure leaves through one place
	private async Task<TResult> RunAsync<TResult>(
		string connectionName,
		StepRunContext? context,
		Func<Func<IFtpConnection, CancellationToken, Task<TResult>>> check,
		CancellationToken cancellationToken)
	{
		TagList tags = new() { { "step.name", context?.StepName } };
		_runs.Add(1, tags);
		List<string> secretForms = [];
		ConnectionDefinition? connection = null;
		try
		{
			Func<IFtpConnection, CancellationToken, Task<TResult>> work = check();
			connection = await connections.GetForStepAsync(connectionName, context?.StepName, cancellationToken).ConfigureAwait(false);
			IFtpConnection session = await connector.OpenAsync(connection, options.AllowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable sessionScope = session.ConfigureAwait(false);
			return await work(session, cancellationToken).ConfigureAwait(false);
		}
		// A cancellation reaches the dispatcher as one, whatever the library made of it
		catch (Exception) when (cancellationToken.IsCancellationRequested)
		{
			throw new OperationCanceledException(cancellationToken);
		}
		catch (Exception exception)
		{
			_failures.Add(1, tags);
			StepFailureException failure = await FtpFailure.CreateAsync(exception, redactor, connection, secretForms).ConfigureAwait(false);
			logger?.LogException(failure.Message, failure);
			throw failure;
		}
	}

	private static StepFailureException Refused(string message) => new(message, failureDetails: null);

	// The factory of the host hands out one meter for a name and a version
	private static Meter MeterOf(IMeterFactory? meterFactory)
		=> meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;
}
