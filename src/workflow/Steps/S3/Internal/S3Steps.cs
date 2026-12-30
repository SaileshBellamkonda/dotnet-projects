// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Amazon.S3;

namespace GoldBull.Workflow.Steps.S3.Internal;

/// <summary>The implementation of <see cref="IS3Steps"/> over a connection of type <c>s3</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="secrets">Reads the settings of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the store says.</param>
/// <param name="options">The allow lists and limits of this registration.</param>
/// <param name="logger">Receives the failures.</param>
/// <param name="meterFactory">Makes the counters of the steps.</param>
internal sealed partial class S3Steps(
	IConnectionSource connections, IConnectionSecrets secrets, IConnectionRedactor redactor, S3StepOptions options,
	ILogger<S3Steps>? logger, IMeterFactory? meterFactory) : IS3Steps
{
	private readonly Counter<long> _runs = MeterOf(meterFactory).CreateCounter<long>("step.s3.runs");
	private readonly Counter<long> _failures = MeterOf(meterFactory).CreateCounter<long>("step.s3.failures");

	/// <inheritdoc/>
	public Task<S3ListResultV1> ListV1Async(S3ListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<S3DeleteResultV1> DeleteV1Async(S3DeleteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<S3SignedLinkResultV1> SignedLinkV1Async(S3SignedLinkRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	// Counts the run and turns whatever it throws into a failure without the secrets of the connection
	private async Task<T> RunAsync<T>(
		string operation, string connectionName, StepRunContext? context, Func<Call, Task<T>> step, CancellationToken cancellationToken)
	{
		TagList tags = new() { { "step.name", context?.StepName } };
		_runs.Add(1, tags);
		Call call = new(connectionName, context?.StepName);
		try
		{
			return await step(call).ConfigureAwait(false);
		}
		// A cancellation reaches the dispatcher as one, whatever the library made of it
		catch (Exception exception) when (cancellationToken.IsCancellationRequested && exception is not StepFailureException)
		{
			throw new OperationCanceledException(cancellationToken);
		}
		catch (Exception exception)
		{
			_failures.Add(1, tags);
			StepFailureException failure = await S3Failure.CreateAsync(
				exception, redactor, call.Connection, $"S3 {operation} on the connection '{connectionName}' failed", call.SecretForms).ConfigureAwait(false);
			logger?.LogException(failure.Message, failure);
			throw failure;
		}
	}

	private async Task<AmazonS3Client> OpenAsync(Call call, CancellationToken cancellationToken)
	{
		call.Connection = await connections.GetForStepAsync(call.ConnectionName, call.StepName, cancellationToken).ConfigureAwait(false);
		return await S3Connector.OpenAsync(secrets, call.Connection, options.AllowPlaintext, call.SecretForms, cancellationToken).ConfigureAwait(false);
	}

	// What can be refused about one object without a connection
	private void RequireObject(string connection, string bucket, string key)
	{
		if (string.IsNullOrWhiteSpace(connection))
		{
			throw Refused("A Connection is required.");
		}

		// With a slash, one bucket would read as another one and a longer key in the allow list
		if (string.IsNullOrWhiteSpace(bucket) || bucket.Contains('/', StringComparison.Ordinal))
		{
			throw Refused("A Bucket is required, and its name holds no '/'.");
		}

		if (string.IsNullOrEmpty(key) || key[0] == '/' || key.Split('/', '\\').Contains(".."))
		{
			throw Refused("A Key is required, which does not start with '/' and has no '..' segment.");
		}

		RequireAllowed($"{bucket}/{key}");
	}

	private void RequireAllowed(string destination)
	{
		if (!new DestinationAllowList(options.AllowedDestinations).IsAllowed(destination))
		{
			throw Refused($"The destination '{destination}' is not listed in S3StepOptions.AllowedDestinations.");
		}
	}

	private static StepFailureException Refused(string message) => new(message, failureDetails: null);

	// The factory of the host hands out one meter for a name and a version
	private static Meter MeterOf(IMeterFactory? meterFactory)
		=> meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	// What one run of a step knows about its connection, which a failure needs
	private sealed class Call(string connectionName, string? stepName)
	{
		public string ConnectionName { get; } = connectionName;

		public string? StepName { get; } = stepName;

		public ConnectionDefinition? Connection { get; set; }

		public List<string> SecretForms { get; } = [];
	}
}
