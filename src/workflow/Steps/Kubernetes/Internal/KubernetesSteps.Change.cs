// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>The steps that change objects. A change is first asked with <c>dryRun=All</c>, and the object the server answers is judged.</summary>
internal sealed partial class KubernetesSteps
{
	private const string FIELD_MANAGER = "goldbull-workflow";
	private const string APPLY_PATCH = "application/apply-patch+yaml";
	private const string MERGE_PATCH = "application/merge-patch+json";
	private const string RESTARTED_AT = "kubectl.kubernetes.io/restartedAt";
	private const int MOST_OBJECTS = 100;
	private const int MOST_CHANGE_ATTEMPTS = 5;

	public Task<KubernetesApplyResultV1> ApplyV1Async(KubernetesApplyRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Kubernetes/Apply", "step.kubernetes_apply", () => ApplyAsync(request, context, cancellationToken), cancellationToken);
	}

	private async Task<KubernetesApplyResultV1> ApplyAsync(KubernetesApplyRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		const string STEP = "Kubernetes/Apply";
		KubernetesGuard.Require(options, "Apply", request.Cluster);
		IReadOnlyList<JsonObject> objects = KubernetesManifest.Read(request.Manifest);
		if (objects.Count > MOST_OBJECTS)
		{
			throw KubernetesRefusal.Of($"{STEP}: the manifest holds more than {MOST_OBJECTS} objects.");
		}

		// The whole manifest is judged before the first request
		List<KubernetesTarget> targets = [];
		HashSet<(string, string?, string?)> seen = [];
		foreach (JsonObject item in objects)
		{
			JsonObject metadata = item["metadata"] as JsonObject ?? throw KubernetesRefusal.Of($"{STEP}: every object needs metadata with a name.");
			string name = Text(metadata["name"]) ?? throw KubernetesRefusal.Of($"{STEP}: every object needs a name; generateName cannot be applied.");
			string? own = metadata["namespace"] is { } given ? Text(given) ?? string.Empty : null;
			KubernetesTarget target = KubernetesGuard.Target(options, Text(item["apiVersion"]), Text(item["kind"]), own ?? request.Namespace, name);
			KubernetesGuard.Workload(options, item, target.Namespace, complete: false);

			// A second document of one object would be judged without the first
			if (!seen.Add((target.GroupKind, target.Namespace, name)))
			{
				throw KubernetesRefusal.Of($"{STEP}: the manifest names one object twice.");
			}

			targets.Add(target);
		}

		using KubernetesCluster cluster = await OpenAsync(request.Cluster, context?.StepName ?? STEP, cancellationToken).ConfigureAwait(false);
		List<string> paths = [];
		foreach (KubernetesTarget target in targets)
		{
			paths.Add(await PathAsync(cluster, STEP, target, cancellationToken).ConfigureAwait(false));
		}

		for (int i = 0; i < objects.Count; i++)
		{
			if (targets[i].Namespace is { } namespaceName)
			{
				objects[i]["metadata"]!["namespace"] = namespaceName;
			}
		}

		List<string?> versions = [];
		for (int i = 0; i < objects.Count; i++)
		{
			versions.Add(await JudgeAsync(cluster, STEP, targets[i], paths[i], APPLY_PATCH, objects[i], cancellationToken).ConfigureAwait(false));
		}

		if (!request.DryRun)
		{
			for (int i = 0; i < objects.Count; i++)
			{
				await ChangeAsync(cluster, STEP, targets[i], paths[i], APPLY_PATCH, objects[i], versions[i], cancellationToken).ConfigureAwait(false);
			}
		}

		return new KubernetesApplyResultV1
		{
			Objects = [.. targets.Select(static target => new KubernetesObjectReferenceV1
			{
				ApiVersion = target.ApiVersion, Kind = target.Kind, Namespace = target.Namespace, Name = target.Name!,
			})],
			DryRun = request.DryRun,
		};
	}

	public Task<KubernetesScaleResultV1> ScaleV1Async(KubernetesScaleRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Kubernetes/Scale", "step.kubernetes_scale", () => ScaleAsync(request, context, cancellationToken), cancellationToken);
	}

	private async Task<KubernetesScaleResultV1> ScaleAsync(KubernetesScaleRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		const string STEP = "Kubernetes/Scale";
		KubernetesGuard.Require(options, "Scale", request.Cluster);
		if (request.Replicas < 0 || request.Kind is not ("Deployment" or "StatefulSet" or "ReplicaSet"))
		{
			throw KubernetesRefusal.Of($"{STEP} sets zero or more replicas of a Deployment, a StatefulSet or a ReplicaSet.");
		}

		KubernetesTarget target = KubernetesGuard.Target(options, "apps/v1", request.Kind, request.Namespace, request.Name);
		JsonObject patch = new() { ["spec"] = new JsonObject { ["replicas"] = request.Replicas } };
		_ = await PatchAsync(request.Cluster, context?.StepName ?? STEP, STEP, target, patch, cancellationToken).ConfigureAwait(false);
		return new KubernetesScaleResultV1 { Replicas = request.Replicas };
	}

	public Task<KubernetesRestartResultV1> RestartV1Async(KubernetesRestartRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Kubernetes/Restart", "step.kubernetes_restart", () => RestartAsync(request, context, cancellationToken), cancellationToken);
	}

	private async Task<KubernetesRestartResultV1> RestartAsync(KubernetesRestartRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		const string STEP = "Kubernetes/Restart";
		KubernetesGuard.Require(options, "Restart", request.Cluster);
		if (request.Kind is not ("Deployment" or "StatefulSet" or "DaemonSet") || string.IsNullOrWhiteSpace(request.RestartedAt))
		{
			throw KubernetesRefusal.Of($"{STEP} restarts a Deployment, a StatefulSet or a DaemonSet, with a value in RestartedAt.");
		}

		KubernetesTarget target = KubernetesGuard.Target(options, "apps/v1", request.Kind, request.Namespace, request.Name);
		JsonObject patch = new()
		{
			["spec"] = new JsonObject
			{
				["template"] = new JsonObject
				{
					["metadata"] = new JsonObject { ["annotations"] = new JsonObject { [RESTARTED_AT] = request.RestartedAt } },
				},
			},
		};
		KubernetesObjectReferenceV1 reference = await PatchAsync(request.Cluster, context?.StepName ?? STEP, STEP, target, patch, cancellationToken)
			.ConfigureAwait(false);
		return new KubernetesRestartResultV1 { Reference = reference };
	}

	public Task<KubernetesDeleteResultV1> DeleteV1Async(KubernetesObjectRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Kubernetes/Delete", "step.kubernetes_delete", () => DeleteAsync(request, context, cancellationToken), cancellationToken);
	}

	private async Task<KubernetesDeleteResultV1> DeleteAsync(KubernetesObjectRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		const string STEP = "Kubernetes/Delete";
		KubernetesGuard.Require(options, "Delete", request.Cluster);
		if (!options.AllowDelete)
		{
			throw KubernetesRefusal.Of($"{STEP} is refused: AllowDelete is off.");
		}

		KubernetesTarget target = KubernetesGuard.Target(options, request.ApiVersion, request.Kind, request.Namespace, request.Name);
		using KubernetesCluster cluster = await OpenAsync(request.Cluster, context?.StepName ?? STEP, cancellationToken).ConfigureAwait(false);

		// Without the policy a deleted job leaves its pods behind
		string path = await PathAsync(cluster, STEP, target, cancellationToken).ConfigureAwait(false) + "?propagationPolicy=Background";
		(HttpStatusCode status, string body) = await cluster.SendAsync(HttpMethod.Delete, path, body: null, contentType: null, cancellationToken)
			.ConfigureAwait(false);
		if (status == HttpStatusCode.NotFound)
		{
			return new KubernetesDeleteResultV1 { Deleted = false };
		}

		return (int)status is >= 200 and < 300
			? new KubernetesDeleteResultV1 { Deleted = true }
			: throw cluster.Failure(STEP, status, body, target.GroupKind != SECRET_KIND);
	}

	private async Task<KubernetesObjectReferenceV1> PatchAsync(
		string clusterName, string stepName, string step, KubernetesTarget target, JsonObject patch, CancellationToken cancellationToken)
	{
		using KubernetesCluster cluster = await OpenAsync(clusterName, stepName, cancellationToken).ConfigureAwait(false);
		string path = await PathAsync(cluster, step, target, cancellationToken).ConfigureAwait(false);
		string? version = await JudgeAsync(cluster, step, target, path, MERGE_PATCH, patch, cancellationToken).ConfigureAwait(false);
		await ChangeAsync(cluster, step, target, path, MERGE_PATCH, patch, version, cancellationToken).ConfigureAwait(false);
		return new KubernetesObjectReferenceV1 { ApiVersion = target.ApiVersion, Kind = target.Kind, Namespace = target.Namespace, Name = target.Name! };
	}

	// Server side apply and patches merge into the live object, so what is judged is the object the server would keep
	private async Task<string?> JudgeAsync(
		KubernetesCluster cluster, string step, KubernetesTarget target, string path, string contentType, JsonObject patch, CancellationToken cancellationToken)
	{
		(HttpStatusCode status, string body) = await cluster.SendAsync(HttpMethod.Patch, path + Query(contentType) + "&dryRun=All", patch, contentType, cancellationToken)
			.ConfigureAwait(false);
		JsonObject merged = cluster.Object(step, status, body, target.GroupKind != SECRET_KIND);
		KubernetesGuard.Workload(options, merged, target.Namespace, complete: true);
		return Text(merged["metadata"]?["resourceVersion"]);
	}

	private async Task ChangeAsync(
		KubernetesCluster cluster, string step, KubernetesTarget target, string path, string contentType, JsonObject patch, string? version,
		CancellationToken cancellationToken)
	{
		HttpStatusCode status;
		string body;
		for (int attempt = 1; ; attempt++)
		{
			// The version that was judged: the server refuses the change when the object has changed since
			if (version is not null)
			{
				if (patch["metadata"] is not JsonObject metadata)
				{
					metadata = [];
					patch["metadata"] = metadata;
				}

				metadata["resourceVersion"] = version;
			}

			(status, body) = await cluster.SendAsync(HttpMethod.Patch, path + Query(contentType), patch, contentType, cancellationToken).ConfigureAwait(false);

			// A controller writes the status of a workload at any time, so the object is judged once more
			if (version is null || status != HttpStatusCode.Conflict || attempt == MOST_CHANGE_ATTEMPTS)
			{
				break;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), cancellationToken).ConfigureAwait(false);
			_ = (patch["metadata"] as JsonObject)?.Remove("resourceVersion");
			version = await JudgeAsync(cluster, step, target, path, contentType, patch, cancellationToken).ConfigureAwait(false);
		}

		JsonObject kept = cluster.Object(step, status, body, target.GroupKind != SECRET_KIND);

		// A new object has no version to tie to. Should another writer have created it meanwhile, this at least fails the step.
		if (version is null)
		{
			KubernetesGuard.Workload(options, kept, target.Namespace, complete: true);
		}
	}

	private static string Query(string contentType) =>
		contentType == APPLY_PATCH ? $"?fieldManager={FIELD_MANAGER}&force=false" : $"?fieldManager={FIELD_MANAGER}";
}
