// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>Reads from an object whether it has finished.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class KubernetesStatus
{
	public const string IN_PROGRESS = "InProgress";
	public const string COMPLETE = "Complete";
	public const string FAILED = "Failed";

	public static (string State, string? Reason) Of(string groupKind, JsonObject item)
	{
		JsonObject? status = item["status"] as JsonObject;
		return groupKind switch
		{
			"batch/Job" => Condition(status, FAILED) is { } failed ? (FAILED, Text(failed["reason"]))
				: Condition(status, COMPLETE) is not null ? (COMPLETE, null) : (IN_PROGRESS, null),
			"core/Pod" => Text(status?["phase"]) switch
			{
				"Succeeded" => (COMPLETE, null),
				"Failed" => (FAILED, Text(status?["reason"])),
				_ => (IN_PROGRESS, null),
			},
			"apps/Deployment" or "apps/StatefulSet" or "apps/ReplicaSet" => Rollout(item, status, Number(item["spec"], "replicas") ?? 1,
				groupKind == "apps/ReplicaSet" ? "replicas" : "updatedReplicas", groupKind == "apps/Deployment" ? "availableReplicas" : "readyReplicas"),
			"apps/DaemonSet" => Rollout(item, status, Number(status, "desiredNumberScheduled") ?? -1, "updatedNumberScheduled", "numberAvailable"),
			_ => ReadyCondition(status),
		};
	}

	private static (string State, string? Reason) Rollout(JsonObject item, JsonObject? status, long wanted, string updated, string available)
	{
		// The status speaks of an older spec until the controller has seen the change
		if (status is null || (Number(status, "observedGeneration") ?? 0) < (Number(item["metadata"], "generation") ?? 0))
		{
			return (IN_PROGRESS, null);
		}

		if (status["conditions"] is JsonArray conditions
			&& conditions.OfType<JsonObject>().Any(static entry => Text(entry["type"]) == "Progressing" && Text(entry["reason"]) == "ProgressDeadlineExceeded"))
		{
			return (FAILED, "ProgressDeadlineExceeded");
		}

		// A count of zero is left out of the status
		bool done = wanted >= 0 && (Number(status, updated) ?? 0) >= wanted && (Number(status, available) ?? 0) >= wanted
			&& (Number(status, "replicas") is not { } total || total <= wanted);
		return (done ? COMPLETE : IN_PROGRESS, null);
	}

	private static (string State, string? Reason) ReadyCondition(JsonObject? status) =>
		status?["conditions"] is JsonArray conditions && conditions.OfType<JsonObject>().FirstOrDefault(static entry => Text(entry["type"]) == "Ready") is { } ready
			? Text(ready["status"]) == "True" ? (COMPLETE, null) : (IN_PROGRESS, null)
			: (COMPLETE, null);

	private static JsonObject? Condition(JsonObject? status, string type) =>
		(status?["conditions"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(entry => Text(entry["type"]) == type && Text(entry["status"]) == "True");

	private static long? Number(JsonNode? parent, string name) =>
		(parent as JsonObject)?[name] is JsonValue value && value.GetValueKind() == JsonValueKind.Number && long.TryParse(value.ToJsonString(), out long number)
			? number
			: null;

	private static string? Text(JsonNode? value) => value is JsonValue text && text.TryGetValue(out string? result) ? result : null;
}
