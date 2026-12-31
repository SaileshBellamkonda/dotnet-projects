// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using System.Text.Json;

using GoldBull.Workflow.Store;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.Workflow.Api.Endpoints;

internal static partial class WorkflowConnectorEndpoints
{
	private const int MAX_CONNECTION_NAME_LENGTH = 255;

	private const int MAX_OPERATION_NAME_LENGTH = 128;

	// The only way the connector test workflow is started. No connection is looked up here, so that the answers are
	// the same for every connection name.
	private static async Task<Results<Created<StartWorkflowResponse>, ProblemHttpResult>> TestAsync(
		HttpContext context, string taskHub, string name, int version, string operation, CancellationToken cancellationToken)
	{
		ConnectorAuditEntry audit = ConnectorAudit.Of(context);
		if (Store(context, taskHub) is not { } store || context.RequestServices.GetKeyedService<IWorkflowClient>(taskHub) is not { } client)
		{
			return HubMissing(context);
		}

		if (store is not IWorkflowConnectorStore connectors)
		{
			return FacetMissing(context);
		}

		if (!WorkflowConnectorLimits.IsValidName(name) || version < 1 || !IsOperationName(operation))
		{
			return Refuse(context, StatusCodes.Status404NotFound, NOT_FOUND);
		}

		string stepName = $"{WorkflowPublishedSteps.PREFIX}{name}/{operation}";
		ConnectorWorkers workers = await ConnectorWorkers.ReadAsync(store, cancellationToken).ConfigureAwait(false);
		if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
			&& !workers.Allows(patterns, [WorkflowPublishedSteps.TEST_WORKFLOW_NAME, stepName]))
		{
			return Refuse(context, StatusCodes.Status403Forbidden, NAMES_REFUSED);
		}

		if (RefuseWorkers(context, workers) is { } refusal)
		{
			return refusal;
		}

		if (workers.Live.Count == 0)
		{
			return Refuse(context, StatusCodes.Status409Conflict, "No live worker of the task hub can run the test.");
		}

		if (await ReadBodyAsync(context, MAX_TEST_BYTES, cancellationToken).ConfigureAwait(false) is not { } body)
		{
			return TooLarge(context, MAX_TEST_BYTES);
		}

		if (ReadTestInput(body, name, version, operation) is not { } input)
		{
			return Refuse(context, StatusCodes.Status400BadRequest, "A test names a connection, and its arguments are a JSON object.");
		}

		try
		{
			if (await connectors.GetConnectorAsync(name, version, cancellationToken: cancellationToken).ConfigureAwait(false) is not { } row)
			{
				return Refuse(context, StatusCodes.Status404NotFound, NOT_FOUND);
			}

			audit.Sha256 = row.Sha256;
			if (row.Status == WorkflowConnectorStatus.Blocked)
			{
				return Refuse(context, StatusCodes.Status409Conflict, "The connector version is blocked.");
			}

			if (context.RequestServices.GetService<IWorkflowConnectorValidator>() is not { } validator)
			{
				return ValidatorMissing(context);
			}

			if (await context.RequestServices.GetRequiredService<ConnectorStepNames>().GetAsync(connectors, validator, row, cancellationToken).ConfigureAwait(false) is not { } steps)
			{
				return Refuse(context, StatusCodes.Status409Conflict, "The stored connector document cannot be run.");
			}

			if (!steps.Contains(stepName, StringComparer.Ordinal))
			{
				return Refuse(context, StatusCodes.Status404NotFound, "The connector version has no such operation.");
			}
		}
		catch (WorkflowStoreConfigurationException exception)
		{
			return Refuse(context, StatusCodes.Status501NotImplemented, exception.Message);
		}

		string? fairnessKey = await context.ResolveFairnessKeyAsync(taskHub, requested: null, cancellationToken).ConfigureAwait(false);
		WorkflowInstanceId started = await client.StartWorkflowAsync(
			Guid.NewGuid().ToString("N"),
			workers.Keyed(WorkflowPublishedSteps.TEST_WORKFLOW_NAME),
			WorkflowPublishedSteps.TEST_WORKFLOW_VERSION,
			new PreSerializedPayload(input),
			fairnessKey is null ? null : new StartWorkflowOptions { FairnessKey = fairnessKey },
			cancellationToken).ConfigureAwait(false);
		return TypedResults.Created(
			new Uri(WorkflowEndpoints.InstanceRouteFor(context, taskHub, started.InstanceId), UriKind.Relative),
			new StartWorkflowResponse { InstanceId = started.InstanceId, ExecutionId = started.ExecutionId });
	}

	private static bool IsOperationName(string operation)
		=> operation is { Length: > 0 and <= MAX_OPERATION_NAME_LENGTH }
			&& operation.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

	// The input of the test workflow, or null for a body that does not name a connection or has arguments that are no object.
	private static string? ReadTestInput(byte[] body, string name, int version, string operation)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(body);
			JsonElement root = document.RootElement;
			if (root.ValueKind != JsonValueKind.Object
				|| !root.TryGetProperty("connection", out JsonElement connection)
				|| connection.ValueKind != JsonValueKind.String
				|| connection.GetString() is not { } named
				|| string.IsNullOrWhiteSpace(named)
				|| named.Length > MAX_CONNECTION_NAME_LENGTH)
			{
				return null;
			}

			bool given = root.TryGetProperty("arguments", out JsonElement arguments) && arguments.ValueKind != JsonValueKind.Null;
			if (given && arguments.ValueKind != JsonValueKind.Object)
			{
				return null;
			}

			ArrayBufferWriter<byte> buffer = new();
			using (Utf8JsonWriter writer = new(buffer))
			{
				writer.WriteStartObject();
				writer.WriteString("connector", name);
				writer.WriteNumber("version", version);
				writer.WriteString("operation", operation);
				writer.WriteString("connection", named);
				if (given)
				{
					writer.WritePropertyName("arguments");
					arguments.WriteTo(writer);
				}

				writer.WriteEndObject();
			}

			return Encoding.UTF8.GetString(buffer.WrittenSpan);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
		{
			// Half a surrogate pair fails only when the text is read or written. The message can quote the body.
			return null;
		}
	}
}
