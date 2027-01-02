// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Serializing;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Api.Webhooks;

/// <content>What a verified delivery does: once, and again only when every earlier attempt failed.</content>
internal sealed partial class WebhookReceiver
{
	/// <summary>Carries out the action of the hook for a verified delivery.</summary>
	/// <remarks>
	/// The answer never waits for a workflow and never holds its state or result. Only a started or repeated
	/// <see cref="WorkflowWebhookAction.Start"/> says where the run is, and reading it there takes a caller with access.
	/// </remarks>
	private async Task<IResult> ActAsync(HttpContext context, string taskHub, WebhookHook hook, Delivery delivery, CancellationToken cancellationToken)
	{
		if (hook.Scheme is SlackWebhookSignatureScheme && TryGetChallenge(delivery.Body, out string? challenge))
		{
			// Echoes what the verified sender sent, nothing of a workflow. Never sniffed into markup.
			context.Response.Headers.XContentTypeOptions = "nosniff";
			return TypedResults.Text(challenge, "text/plain; charset=utf-8");
		}

		string key = DeliveryKey(hook, delivery);
		WorkflowWebhookEvent webhookEvent = new(
			hook.Name,
			key,
			hook.Scheme.GetEventType(context.Request.Headers, delivery.Body),
			delivery.ReceivedAt,
			delivery.Body,
			CopyHeaders(context.Request.Headers, hook.Options.AllowedHeaders));
		string eventText = JsonPayloadSerializer.Default.Serialize(webhookEvent)!;
		JsonNode? document = JsonNode.Parse(eventText);

		if (hook.Filter is { } filter && !(filter.TryEvaluateBoolean(document, out bool matched) && matched))
		{
			return TypedResults.Ok();
		}

		if (context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not { } store
			|| context.RequestServices.GetKeyedService<IWorkflowClient>(taskHub) is not { } client)
		{
			return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound);
		}

		string? input = hook.Input is { } projection ? projection.Evaluate(document)?.ToJsonString() : eventText;
		string prefix = $"webhook-{hook.Name.Replace('.', ':')}-{key}-";

		return hook.Options.Action == WorkflowWebhookAction.RaiseEvent
			? await RaiseAsync(hook, store, client, prefix, document, input, cancellationToken).ConfigureAwait(false)
			: await StartAsync(context, taskHub, hook, store, client, prefix, input, cancellationToken).ConfigureAwait(false);
	}

	private async Task<IResult> StartAsync(
		HttpContext context,
		string taskHub,
		WebhookHook hook,
		IWorkflowStore store,
		IWorkflowClient client,
		string prefix,
		string? input,
		CancellationToken cancellationToken)
	{
		Outcome outcome = await RunOnceAsync(
			store as IWorkflowStateStore,
			prefix,
			hook,
			before: null,
			instanceId => client.StartWorkflowAsync(
				instanceId,
				hook.Options.WorkflowName,
				hook.Options.WorkflowVersion,
				new PreSerializedPayload(input),
				hook.Options.FairnessKey is { } fairnessKey ? new StartWorkflowOptions { FairnessKey = fairnessKey } : null,
				cancellationToken),
			cancellationToken).ConfigureAwait(false);

		if (outcome.InstanceId is not { } instanceId)
		{
			return outcome.Refusal!;
		}

		string location = WorkflowEndpoints.InstanceRouteFor(context, taskHub, instanceId);
		if (outcome.Started)
		{
			return TypedResults.Accepted(new Uri(location, UriKind.Relative));
		}

		context.Response.Headers.Location = location;
		return TypedResults.Ok();
	}

	/// <summary>Raises the event through the relay workflow, which a worker runs under the delivery key.</summary>
	private async Task<IResult> RaiseAsync(
		WebhookHook hook,
		IWorkflowStore store,
		IWorkflowClient client,
		string prefix,
		JsonNode? document,
		string? data,
		CancellationToken cancellationToken)
	{
		if (store is not IWorkflowStateStore state)
		{
			// The target's workflow name has to be checked before anything is sent to it.
			return TypedResults.Problem(statusCode: StatusCodes.Status501NotImplemented);
		}

		string? target = null;
		Outcome outcome = await RunOnceAsync(
			state,
			prefix,
			hook,
			async () =>
			{
				if (!hook.InstanceId!.TryEvaluateString(document, out target)
					|| EntityInstanceId.IsEntity(target)
					|| !InstanceIdRule.TryValidate(target, "InstanceId", out _)
					|| await state.GetWorkflowStateAsync(target, executionId: null, cancellationToken).ConfigureAwait(false) is not { } snapshot
					|| !string.Equals(snapshot.Name, hook.Options.WorkflowName, StringComparison.Ordinal))
				{
					return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound);
				}

				return await EventRelay.IsServedAsync(store as IWorkflowWorkerRegistry, cancellationToken).ConfigureAwait(false)
					? null
					: TypedResults.Problem("No worker runs the event relay.", statusCode: StatusCodes.Status503ServiceUnavailable);
			},
			instanceId => client.StartWorkflowAsync(
				instanceId,
				WorkflowConstants.WORKFLOW_EVENT_RELAY_NAME,
				WorkflowConstants.WORKFLOW_EVENT_RELAY_VERSION,
				new PreSerializedPayload(JsonPayloadSerializer.Default.Serialize(new EventRelayWorkflowInput
				{
					InstanceId = target!,
					EventName = hook.Options.EventName!,
					Data = data is null ? null : JsonElement.Parse(data),
				})),
				new StartWorkflowOptions { IsHidden = true, FairnessKey = hook.Options.FairnessKey },
				cancellationToken),
			cancellationToken).ConfigureAwait(false);

		if (outcome.InstanceId is null)
		{
			return outcome.Refusal!;
		}

		return outcome.Started ? TypedResults.StatusCode(StatusCodes.Status202Accepted) : TypedResults.Ok();
	}

	/// <summary>
	/// Starts one instance for a delivery, unless an attempt that did not fail already exists. After a failed attempt the
	/// next number is used, up to the limit of the hook; no existing instance is ever replaced.
	/// </summary>
	private async Task<Outcome> RunOnceAsync(
		IWorkflowStateStore? state,
		string prefix,
		WebhookHook hook,
		Func<Task<IResult?>>? before,
		Func<string, Task> start,
		CancellationToken cancellationToken)
	{
		int attempts = hook.Options.MaxStartAttempts;
		string instanceId = prefix + "1";

		// A round is repeated only when another request took the id in between.
		for (int round = 0; round < attempts + 1; round++)
		{
			(string? existing, int next) = await FindAttemptAsync(state, prefix, attempts, cancellationToken).ConfigureAwait(false);
			if (existing is not null)
			{
				return new Outcome(existing, Started: false, Refusal: null);
			}

			if (next > attempts)
			{
				LogAttemptsUsedUp(_logger, hook.Name, attempts);
				return new Outcome(null, Started: false, TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity));
			}

			if (before is not null && await before().ConfigureAwait(false) is { } refusal)
			{
				return new Outcome(null, Started: false, refusal);
			}

			instanceId = prefix + next.ToString(CultureInfo.InvariantCulture);
			try
			{
				await start(instanceId).ConfigureAwait(false);
				return new Outcome(instanceId, Started: true, Refusal: null);
			}
			catch (WorkflowInstanceAlreadyExistsException) when (state is not null)
			{
				// Another request started it: the next round reads what it is.
			}
			catch (WorkflowInstanceAlreadyExistsException)
			{
				break;
			}
		}

		// The id is taken, and nothing can be read about it, so it counts as the delivery's run.
		return new Outcome(instanceId, Started: false, Refusal: null);
	}

	/// <summary>Reads every attempt, so that a purged early one cannot hide a later one that runs.</summary>
	/// <returns>A task completing with the latest attempt that did not fail, if any, and the number of the next attempt.</returns>
	private static async Task<(string? Existing, int Next)> FindAttemptAsync(IWorkflowStateStore? state, string prefix, int attempts, CancellationToken cancellationToken)
	{
		string? existing = null;
		int highest = 0;
		for (int number = 1; state is not null && number <= attempts; number++)
		{
			string instanceId = prefix + number.ToString(CultureInfo.InvariantCulture);
			if (await state.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken).ConfigureAwait(false) is { } snapshot)
			{
				highest = number;
				if (snapshot.Status != WorkflowStatus.Failed)
				{
					existing = instanceId;
				}
			}
		}

		return (existing, highest + 1);
	}

	/// <summary>Names a delivery by its hook and identity, and by the time window when the hook has one.</summary>
	private static string DeliveryKey(WebhookHook hook, Delivery delivery)
	{
		using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

		// No hook name holds a newline, so the parts cannot run into each other.
		hash.AppendData(Encoding.UTF8.GetBytes(hook.Name + "\n"));
		if (hook.Options.DeduplicationWindow is { } window)
		{
			hash.AppendData(Encoding.UTF8.GetBytes((delivery.ReceivedAt.UtcTicks / window.Ticks).ToString(CultureInfo.InvariantCulture) + "\n"));
		}

		hash.AppendData(delivery.Identity.Span);
		return Convert.ToHexStringLower(hash.GetHashAndReset());
	}

	private static Dictionary<string, string> CopyHeaders(IHeaderDictionary headers, IReadOnlyList<string> allowed)
	{
		Dictionary<string, string> copied = new(StringComparer.OrdinalIgnoreCase);
		foreach (string name in allowed)
		{
			if (headers.TryGetValue(name, out Microsoft.Extensions.Primitives.StringValues values))
			{
				copied[name] = values.ToString();
			}
		}

		return copied;
	}

	private static bool TryGetChallenge(JsonNode? body, [NotNullWhen(true)] out string? challenge)
	{
		challenge = null;
		return body is JsonObject message
			&& message["type"] is JsonValue type && type.TryGetValue(out string? kind) && kind == "url_verification"
			&& message["challenge"] is JsonValue value && value.TryGetValue(out challenge);
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "Webhook '{Hook}' refused a delivery whose {Attempts} attempts all failed.")]
	private static partial void LogAttemptsUsedUp(ILogger logger, string hook, int attempts);

	/// <summary>What became of a delivery.</summary>
	/// <param name="InstanceId">The instance of the delivery, or <see langword="null"/> when it was refused.</param>
	/// <param name="Started">Whether this request started it.</param>
	/// <param name="Refusal">The answer of a refused delivery.</param>
	private sealed record Outcome(string? InstanceId, bool Started, IResult? Refusal);
}
