// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Azure.Storage.Blobs;

namespace GoldBull.Workflow.Steps.AzureBlob.Internal;

/// <summary>The implementation of <see cref="IAzureBlobSteps"/> over a connection of type <c>azure-storage</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="connector">Makes the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the account says.</param>
/// <param name="options">The allow lists and limits of this registration.</param>
/// <param name="logger">Receives the failures.</param>
/// <param name="meterFactory">Makes the counters of the steps.</param>
internal sealed partial class AzureBlobSteps(
	IConnectionSource connections, AzureBlobConnector connector, IConnectionRedactor redactor, AzureBlobStepOptions options,
	ILogger<AzureBlobSteps>? logger, IMeterFactory? meterFactory) : IAzureBlobSteps
{
	private readonly Counter<long> _runs = MeterOf(meterFactory).CreateCounter<long>("step.azureblob.runs");
	private readonly Counter<long> _failures = MeterOf(meterFactory).CreateCounter<long>("step.azureblob.failures");

	/// <inheritdoc/>
	public Task<AzureBlobListResultV1> ListV1Async(AzureBlobListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<AzureBlobDeleteResultV1> DeleteV1Async(AzureBlobDeleteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<AzureBlobSignedLinkResultV1> SignedLinkV1Async(AzureBlobSignedLinkRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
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
			StepFailureException failure = await AzureBlobFailure.CreateAsync(
				exception, redactor, call.Connection, $"AzureBlob {operation} on the connection '{connectionName}' failed", call.SecretForms).ConfigureAwait(false);
			logger?.LogException(failure.Message, failure);
			throw failure;
		}
	}

	private async Task<BlobContainerClient> OpenAsync(Call call, string container, CancellationToken cancellationToken)
	{
		call.Connection = await connections.GetForStepAsync(call.ConnectionName, call.StepName, cancellationToken).ConfigureAwait(false);
		BlobServiceClient client = await connector.OpenAsync(call.Connection, options.AllowPlaintext, call.SecretForms, cancellationToken).ConfigureAwait(false);
		return client.GetBlobContainerClient(container);
	}

	// What can be refused about one blob without a connection
	private void RequireObject(string connection, string container, string key)
	{
		RequireContainer(connection, container);
		if (string.IsNullOrEmpty(key) || key[0] == '/' || HasParentSegment(key))
		{
			throw Refused("A Key is required, which does not start with '/' and has no '..' segment.");
		}

		RequireAllowed($"{container}/{key}");
	}

	private static void RequireContainer(string connection, string container)
	{
		if (string.IsNullOrWhiteSpace(connection))
		{
			throw Refused("A Connection is required.");
		}

		// With a slash, one container would read as another one and a longer key in the allow list
		if (string.IsNullOrWhiteSpace(container) || container.Contains('/', StringComparison.Ordinal))
		{
			throw Refused("A Container is required, and its name holds no '/'.");
		}
	}

	private static bool HasParentSegment(string key) => key.Split('/', '\\').Contains("..");

	private void RequireAllowed(string destination)
	{
		if (!new DestinationAllowList(options.AllowedDestinations).IsAllowed(destination))
		{
			throw Refused($"The destination '{destination}' is not listed in AzureBlobStepOptions.AllowedDestinations.");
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
