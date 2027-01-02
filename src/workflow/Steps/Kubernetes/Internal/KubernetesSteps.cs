// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Net;
using System.Text.Json.Nodes;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>Runs the steps of <see cref="IKubernetesSteps"/>. Each one asks the guard before it opens the connection.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed partial class KubernetesSteps(
	IConnectionSource source, IConnectionSecrets secrets, IConnectionRedactor redactor, KubernetesStepOptions options, ILogger<KubernetesSteps>? logger = null,
	IMeterFactory? meterFactory = null)
	: IKubernetesSteps
{
	private const int LONGEST_OBJECT = 256 * 1024;
	private const int LONGEST_LIST = 1024 * 1024;
	private const string LAST_APPLIED = "kubectl.kubernetes.io/last-applied-configuration";
	private const string SECRET_KIND = "core/Secret";

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	public Task<KubernetesGetResultV1> GetV1Async(KubernetesGetRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Kubernetes/Get", "step.kubernetes_get", () => GetAsync(request, context, cancellationToken), cancellationToken);
	}

	private async Task<KubernetesGetResultV1> GetAsync(KubernetesGetRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		const string STEP = "Kubernetes/Get";
		KubernetesGuard.Require(options, "Get", request.Cluster);
		KubernetesTarget target = KubernetesGuard.Target(options, request.ApiVersion, request.Kind, request.Namespace, request.Name);

		using KubernetesCluster cluster = await OpenAsync(request.Cluster, context?.StepName ?? STEP, cancellationToken).ConfigureAwait(false);
		string path = await PathAsync(cluster, STEP, target, cancellationToken).ConfigureAwait(false);
		(HttpStatusCode status, string body) = await cluster.SendAsync(HttpMethod.Get, path, body: null, contentType: null, cancellationToken).ConfigureAwait(false);
		if (status == HttpStatusCode.NotFound)
		{
			return new KubernetesGetResultV1 { Found = false };
		}

		JsonObject item = cluster.Object(STEP, status, body, target.GroupKind != SECRET_KIND);
		(KubernetesObjectV1 read, bool truncated, _) = Read(cluster, target, item, request.IncludeObject);
		return new KubernetesGetResultV1 { Found = true, Item = read, Truncated = truncated };
	}

	public Task<KubernetesListResultV1> ListV1Async(KubernetesListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Kubernetes/List", "step.kubernetes_list", () => ListAsync(request, context, cancellationToken), cancellationToken);
	}

	private async Task<KubernetesListResultV1> ListAsync(KubernetesListRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		const string STEP = "Kubernetes/List";
		KubernetesGuard.Require(options, "List", request.Cluster);
		KubernetesTarget target = KubernetesGuard.Target(options, request.ApiVersion, request.Kind, request.Namespace);

		using KubernetesCluster cluster = await OpenAsync(request.Cluster, context?.StepName ?? STEP, cancellationToken).ConfigureAwait(false);
		string path = await PathAsync(cluster, STEP, target, cancellationToken).ConfigureAwait(false)
			+ "?limit=" + options.MaxListItems.ToString(System.Globalization.CultureInfo.InvariantCulture);
		if (!string.IsNullOrEmpty(request.LabelSelector))
		{
			path += "&labelSelector=" + Uri.EscapeDataString(request.LabelSelector);
		}

		(HttpStatusCode status, string body) = await cluster.SendAsync(HttpMethod.Get, path, body: null, contentType: null, cancellationToken).ConfigureAwait(false);
		JsonObject list = cluster.Object(STEP, status, body, target.GroupKind != SECRET_KIND);
		JsonArray items = list["items"] as JsonArray ?? [];
		bool truncated = items.Count > options.MaxListItems || !string.IsNullOrEmpty(Text(list["metadata"]?["continue"]));

		List<KubernetesObjectV1> read = [];
		int length = 0;
		foreach (JsonObject item in items.OfType<JsonObject>().Take(options.MaxListItems))
		{
			(KubernetesObjectV1 entry, bool cut, int written) = Read(cluster, target, item, request.IncludeObjects && length < LONGEST_LIST);
			length += written;
			truncated |= cut || (request.IncludeObjects && entry.Json is null && target.GroupKind != SECRET_KIND);
			read.Add(entry);
		}

		return new KubernetesListResultV1 { Items = read, Truncated = truncated };
	}

	public Task<KubernetesStatusResultV1> GetStatusV1Async(KubernetesObjectRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Kubernetes/GetStatus", "step.kubernetes_get_status", () => GetStatusAsync(request, context, cancellationToken), cancellationToken);
	}

	private async Task<KubernetesStatusResultV1> GetStatusAsync(KubernetesObjectRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		const string STEP = "Kubernetes/GetStatus";
		KubernetesGuard.Require(options, "GetStatus", request.Cluster);
		KubernetesTarget target = KubernetesGuard.Target(options, request.ApiVersion, request.Kind, request.Namespace, request.Name);

		using KubernetesCluster cluster = await OpenAsync(request.Cluster, context?.StepName ?? STEP, cancellationToken).ConfigureAwait(false);
		string path = await PathAsync(cluster, STEP, target, cancellationToken).ConfigureAwait(false);
		(HttpStatusCode status, string body) = await cluster.SendAsync(HttpMethod.Get, path, body: null, contentType: null, cancellationToken).ConfigureAwait(false);
		if (status == HttpStatusCode.NotFound)
		{
			return new KubernetesStatusResultV1 { Found = false, State = KubernetesStatus.IN_PROGRESS };
		}

		(string state, string? reason) = KubernetesStatus.Of(target.GroupKind, cluster.Object(STEP, status, body, target.GroupKind != SECRET_KIND));
		return new KubernetesStatusResultV1 { Found = true, State = state, Reason = reason is null ? null : KubernetesCluster.Cut(cluster.Redact(reason), 200) };
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure becomes a StepFailureException that holds no secret.")]
	private async Task<T> GuardAsync<T>(string step, string meter, Func<Task<T>> run, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>(meter + ".active");
		_meter.CreateCounter<long>(meter + ".runs").Add(1);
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
			_meter.CreateCounter<long>(meter + ".failures").Add(1);

			// Another message could repeat what a server sent, so only the type goes on
			throw exception switch
			{
				StepFailureException refused => refused,
				// Its message names the connection and the reason only
				ConnectionException connection when connection.Reason is ConnectionFailureReason.UnknownConnection or ConnectionFailureReason.StepNotAllowed
					or ConnectionFailureReason.UnknownAuthentication or ConnectionFailureReason.RequestRefused or ConnectionFailureReason.AddressBlocked
					=> KubernetesRefusal.Of(connection.Message),
				ConnectionException connection => new StepFailureException(connection.Message, connection),
				_ => new StepFailureException($"{step} failed with {exception.GetType().Name}.", (FailureDetails?)null),
			};
		}
		finally
		{
			active.Add(-1);
		}
	}

	private async Task<KubernetesCluster> OpenAsync(string name, string stepName, CancellationToken cancellationToken)
	{
		try
		{
			ConnectionDefinition connection = await source.GetForStepAsync(name, stepName, cancellationToken).ConfigureAwait(false);
			return await KubernetesCluster.OpenAsync(connection, secrets, redactor, logger, cancellationToken).ConfigureAwait(false);
		}
		catch (ConnectionException exception)
		{
			// Its message names the connection and the reason only
			bool final = exception.Reason is ConnectionFailureReason.UnknownConnection or ConnectionFailureReason.StepNotAllowed
				or ConnectionFailureReason.UnknownAuthentication or ConnectionFailureReason.RequestRefused or ConnectionFailureReason.AddressBlocked;
			throw final ? KubernetesRefusal.Of(exception.Message) : new StepFailureException(exception.Message, exception);
		}
		catch (InvalidOperationException exception)
		{
			// A setting of the connection that cannot be used; the message names the setting and never its value
			throw KubernetesRefusal.Of(exception.Message);
		}
	}

	// Asks the cluster for the plural name of the kind and whether it lives in a namespace
	private static async Task<string> PathAsync(KubernetesCluster cluster, string step, KubernetesTarget target, CancellationToken cancellationToken)
	{
		(HttpStatusCode status, string body) = await cluster.SendAsync(HttpMethod.Get, target.Root, body: null, contentType: null, cancellationToken)
			.ConfigureAwait(false);
		JsonObject list = cluster.Object(step, status, body);
		JsonObject resource = (list["resources"] as JsonArray)?.OfType<JsonObject>()
			.FirstOrDefault(entry => Text(entry["kind"]) == target.Kind && Text(entry["name"]) is { } plural && !plural.Contains('/', StringComparison.Ordinal))
			?? throw KubernetesRefusal.Of($"{step}: the cluster has no kind '{target.Kind}' in '{target.ApiVersion}'.");

		string name = Text(resource["name"])!;
		KubernetesGuard.RequireName(name);
		bool namespaced = resource["namespaced"]?.GetValueKind() == JsonValueKind.True;
		if (namespaced != (target.Namespace is not null))
		{
			throw KubernetesRefusal.Of(namespaced
				? $"{step}: the kind '{target.GroupKind}' needs a namespace."
				: $"{step}: the kind '{target.GroupKind}' is cluster scoped and takes no namespace.");
		}

		string path = target.Root;
		if (target.Namespace is not null)
		{
			path += "/namespaces/" + target.Namespace;
		}

		path += "/" + name;
		return target.Name is null ? path : path + "/" + Uri.EscapeDataString(target.Name);
	}

	private static (KubernetesObjectV1 Object, bool Truncated, int Length) Read(KubernetesCluster cluster, KubernetesTarget target, JsonObject item, bool include)
	{
		// Both can repeat the values of a secret, or of anything else that was applied
		if (item["metadata"] is JsonObject metadata)
		{
			_ = metadata.Remove("managedFields");
			_ = (metadata["annotations"] as JsonObject)?.Remove(LAST_APPLIED);
		}

		KubernetesObjectReferenceV1 reference = Reference(cluster, target, item);
		if (target.GroupKind == SECRET_KIND)
		{
			string[] keys = [.. Keys(item["data"]).Concat(Keys(item["stringData"])).Distinct(StringComparer.Ordinal).Select(cluster.Redact)];
			return (new KubernetesObjectV1 { Reference = reference, SecretKeys = keys }, false, 0);
		}

		if (!include)
		{
			return (new KubernetesObjectV1 { Reference = reference }, false, 0);
		}

		// The items of a list leave these two out
		item["apiVersion"] ??= target.ApiVersion;
		item["kind"] ??= target.Kind;
		string json = cluster.Redact(item.ToJsonString());
		return json.Length > LONGEST_OBJECT
			? (new KubernetesObjectV1 { Reference = reference }, true, 0)
			: (new KubernetesObjectV1 { Reference = reference, Json = json }, false, json.Length);

		static IEnumerable<string> Keys(JsonNode? node) => node is JsonObject values ? values.Select(static entry => entry.Key) : [];
	}

	private static KubernetesObjectReferenceV1 Reference(KubernetesCluster cluster, KubernetesTarget target, JsonObject item)
	{
		string? namespaceName = Text(item["metadata"]?["namespace"]) ?? target.Namespace;
		return new KubernetesObjectReferenceV1
		{
			ApiVersion = target.ApiVersion,
			Kind = target.Kind,
			Namespace = namespaceName is null ? null : cluster.Redact(namespaceName),
			Name = cluster.Redact(Text(item["metadata"]?["name"]) ?? target.Name ?? string.Empty),
		};
	}

	private static string? Text(JsonNode? value) => value is JsonValue text && text.TryGetValue(out string? result) ? result : null;
}
