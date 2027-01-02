// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>Jobs and logs.</summary>
internal sealed partial class KubernetesSteps
{
	private const string SPEC_HASH = "goldbull.net/spec-hash";
	private const int LOG_MARGIN = 4096;

	public Task<KubernetesCreateJobResultV1> CreateJobV1Async(
		KubernetesCreateJobRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Kubernetes/CreateJob", "step.kubernetes_create_job", () => CreateJobAsync(request, context, cancellationToken), cancellationToken);
	}

	private async Task<KubernetesCreateJobResultV1> CreateJobAsync(KubernetesCreateJobRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		const string STEP = "Kubernetes/CreateJob";
		KubernetesGuard.Require(options, "CreateJob", request.Cluster);
		if (string.IsNullOrWhiteSpace(request.Key))
		{
			throw KubernetesRefusal.Of($"{STEP} needs a Key, which names the job.");
		}

		IReadOnlyList<JsonObject> objects = KubernetesManifest.Read(request.Manifest);
		JsonObject job = objects[0];
		if (objects.Count != 1 || Text(job["apiVersion"]) != "batch/v1" || Text(job["kind"]) != "Job" || job["metadata"] is not (null or JsonObject))
		{
			throw KubernetesRefusal.Of($"{STEP} takes one batch/v1 Job.");
		}

		JsonObject metadata = job["metadata"] as JsonObject ?? [];
		job["metadata"] = metadata;
		if (metadata["namespace"] is { } own && Text(own) != request.Namespace)
		{
			throw KubernetesRefusal.Of($"{STEP}: the manifest names another namespace than the request.");
		}

		KubernetesTarget target = KubernetesGuard.Target(options, "batch/v1", "Job", request.Namespace);
		KubernetesGuard.Workload(options, job, request.Namespace, complete: false);

		_ = metadata.Remove("name");
		_ = metadata.Remove("generateName");
		metadata["namespace"] = request.Namespace;
		string hash = Hash(Canonical(job)!.ToJsonString());
		string name = "job-" + Hash(request.Key)[..32];
		metadata["name"] = name;
		if (metadata["labels"] is not JsonObject labels)
		{
			labels = [];
			metadata["labels"] = labels;
		}

		labels[SPEC_HASH] = hash;

		using KubernetesCluster cluster = await OpenAsync(request.Cluster, context?.StepName ?? STEP, cancellationToken).ConfigureAwait(false);
		string path = await PathAsync(cluster, STEP, target, cancellationToken).ConfigureAwait(false);
		if (await ExistingAsync(cluster, STEP, path, name, hash, cancellationToken).ConfigureAwait(false))
		{
			return new KubernetesCreateJobResultV1 { Name = name, Created = false };
		}

		string query = $"?fieldManager={FIELD_MANAGER}";
		(HttpStatusCode status, string body) = await cluster.SendAsync(HttpMethod.Post, path + query + "&dryRun=All", job, contentType: null, cancellationToken)
			.ConfigureAwait(false);
		if (status != HttpStatusCode.Conflict)
		{
			KubernetesGuard.Workload(options, cluster.Object(STEP, status, body), request.Namespace, complete: true);
			(status, body) = await cluster.SendAsync(HttpMethod.Post, path + query, job, contentType: null, cancellationToken).ConfigureAwait(false);
		}

		if (status != HttpStatusCode.Conflict)
		{
			_ = cluster.Object(STEP, status, body);
			return new KubernetesCreateJobResultV1 { Name = name, Created = true };
		}

		return await ExistingAsync(cluster, STEP, path, name, hash, cancellationToken).ConfigureAwait(false)
			? new KubernetesCreateJobResultV1 { Name = name, Created = false }
			: throw cluster.Failure(STEP, status, body);
	}

	public Task<KubernetesLogsResultV1> GetLogsV1Async(KubernetesGetLogsRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Kubernetes/GetLogs", "step.kubernetes_get_logs", () => GetLogsAsync(request, context, cancellationToken), cancellationToken);
	}

	private async Task<KubernetesLogsResultV1> GetLogsAsync(KubernetesGetLogsRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		const string STEP = "Kubernetes/GetLogs";
		KubernetesGuard.Require(options, "GetLogs", request.Cluster);
		if (request.Kind is not ("Job" or "Pod") || request.TailLines is <= 0)
		{
			throw KubernetesRefusal.Of($"{STEP} reads the logs of a Job or a Pod; TailLines is above zero.");
		}

		KubernetesTarget target = KubernetesGuard.Target(options, request.Kind == "Job" ? "batch/v1" : "v1", request.Kind, request.Namespace, request.Name);
		if (request.Container is not null)
		{
			KubernetesGuard.RequireName(request.Container);
		}

		if (request.OmitOutput)
		{
			return new KubernetesLogsResultV1();
		}

		using KubernetesCluster cluster = await OpenAsync(request.Cluster, context?.StepName ?? STEP, cancellationToken).ConfigureAwait(false);
		string pods = $"api/v1/namespaces/{target.Namespace}/pods";
		string pod = request.Name;
		if (request.Kind == "Job")
		{
			// The label of a job can be given to any pod, so the job says which pods are its own
			(HttpStatusCode read, string job) = await cluster.SendAsync(
				HttpMethod.Get, $"apis/batch/v1/namespaces/{target.Namespace}/jobs/{Uri.EscapeDataString(request.Name)}", body: null, contentType: null,
				cancellationToken).ConfigureAwait(false);
			if (read == HttpStatusCode.NotFound || Text(cluster.Object(STEP, read, job)["metadata"]?["uid"]) is not { Length: > 0 } uid)
			{
				return new KubernetesLogsResultV1();
			}

			(HttpStatusCode found, string list) = await cluster.SendAsync(
				HttpMethod.Get, pods + "?labelSelector=" + Uri.EscapeDataString("job-name=" + request.Name), body: null, contentType: null, cancellationToken)
				.ConfigureAwait(false);

			// A job that was tried again has several pods; the last one tells how it ended
			string? last = (cluster.Object(STEP, found, list)["items"] as JsonArray)?.OfType<JsonObject>()
				.Where(entry => (entry["metadata"]?["ownerReferences"] as JsonArray)?.OfType<JsonObject>()
					.Any(owner => Text(owner["uid"]) == uid && owner["controller"]?.GetValueKind() == JsonValueKind.True) == true)
				.OrderBy(static entry => Text(entry["metadata"]?["creationTimestamp"]), StringComparer.Ordinal)
				.Select(static entry => Text(entry["metadata"]?["name"]))
				.LastOrDefault();
			if (last is null)
			{
				return new KubernetesLogsResultV1();
			}

			pod = last;
			KubernetesGuard.RequireName(pod);
		}

		// Read past the cap, so that the secrets are replaced before the text is cut
		long limit = options.MaxLogLength + LOG_MARGIN;
		StringBuilder path = new($"{pods}/{Uri.EscapeDataString(pod)}/log?limitBytes={limit}");
		if (request.Container is not null)
		{
			_ = path.Append("&container=").Append(Uri.EscapeDataString(request.Container));
		}

		if (request.TailLines is { } lines)
		{
			_ = path.Append(System.Globalization.CultureInfo.InvariantCulture, $"&tailLines={lines}");
		}

		(HttpStatusCode status, string body) = await cluster.SendAsync(HttpMethod.Get, path.ToString(), body: null, contentType: null, cancellationToken)
			.ConfigureAwait(false);
		if ((int)status is < 200 or >= 300)
		{
			throw cluster.Failure(STEP, status, body);
		}

		bool limited = Encoding.UTF8.GetByteCount(body) >= limit;
		string text = cluster.Redact(body);

		// The end of a limited read can hold half a secret, so the margin is dropped with it
		int most = limited ? Math.Clamp(text.Length - LOG_MARGIN, 0, options.MaxLogLength) : options.MaxLogLength;
		return new KubernetesLogsResultV1
		{
			Logs = text.Length == 0 ? null : KubernetesCluster.Cut(text, most),
			Truncated = limited || text.Length > most,
		};
	}

	// True when the job of this name is the one that was asked for
	private static async Task<bool> ExistingAsync(
		KubernetesCluster cluster, string step, string path, string name, string hash, CancellationToken cancellationToken)
	{
		(HttpStatusCode status, string body) = await cluster.SendAsync(HttpMethod.Get, $"{path}/{name}", body: null, contentType: null, cancellationToken)
			.ConfigureAwait(false);
		if (status == HttpStatusCode.NotFound)
		{
			return false;
		}

		return Text(cluster.Object(step, status, body)["metadata"]?["labels"]?[SPEC_HASH]) == hash
			? true
			: throw KubernetesRefusal.Of($"{step}: the key was used for another job, '{name}' exists.");
	}

	// The same job written in another order has the same hash
	private static JsonNode? Canonical(JsonNode? node) => node switch
	{
		JsonObject item => new JsonObject(item.OrderBy(static entry => entry.Key, StringComparer.Ordinal)
			.Select(static entry => KeyValuePair.Create(entry.Key, Canonical(entry.Value)))),
		JsonArray list => new JsonArray([.. list.Select(Canonical)]),
		null => null,
		_ => node.DeepClone(),
	};

	// Cut to what a label may hold
	private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..40];
}
