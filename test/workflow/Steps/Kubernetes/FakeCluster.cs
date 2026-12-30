// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Kubernetes.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>
/// An API server on the loopback address: discovery, and objects by path that a patch is merged into, as server side apply does. A dry run stores
/// nothing, and a patch with a stale version is a conflict.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed class FakeCluster : IDisposable
{
	public const string TOKEN = "kube-token-8c1d5a42";

	private int _version = 1;

	public FakeCluster() => Server = new LoopbackServer((request, _) => Answer(request));

	public LoopbackServer Server { get; }

	/// <summary>Gets the objects by their path, such as <c>api/v1/namespaces/apps/pods/web</c>.</summary>
	public ConcurrentDictionary<string, string> Objects { get; } = new();

	public ConcurrentQueue<string> Logs { get; } = new();

	/// <summary>Gets or sets an answer that replaces the usual one; it takes the method and the path with its query.</summary>
	public Func<string, string, string?>? Override { get; set; }

	public string PodLog { get; set; } = "done";

	/// <summary>Gets the method and target of each request.</summary>
	public IEnumerable<string> Calls => Server.Requests.Select(static request => request[..request.IndexOf(" HTTP/", StringComparison.Ordinal)]);

	public static KubernetesStepOptions Allowing(params string[] kinds)
	{
		KubernetesStepOptions options = new();
		options.AllowedClusters.Add("k8s");
		options.AllowedNamespaces.Add("apps");
		foreach (string kind in kinds.Length > 0 ? kinds : ["apps/Deployment", "batch/Job", "core/Pod", "core/ConfigMap", "core/Secret"])
		{
			options.AllowedKinds.Add(kind);
		}

		foreach (string verb in (string[])["Apply", "Get", "List", "Delete", "Scale", "Restart", "GetStatus", "CreateJob", "GetLogs"])
		{
			options.AllowedVerbs.Add(verb);
		}

		return options;
	}

	public string Kubeconfig => $$$"""
		apiVersion: v1
		kind: Config
		current-context: test
		clusters: [{name: test, cluster: {server: "{{{Server.Address.AbsoluteUri}}}"}}]
		contexts: [{name: test, context: {cluster: test, user: test}}]
		users: [{name: test, user: {token: {{{TOKEN}}}}}]
		""";

	public Dictionary<string, string?> Settings => new()
	{
		["Connections:k8s:Type"] = "kubernetes",
		["Connections:k8s:Kubeconfig"] = Kubeconfig,
	};

	public ServiceProvider Services(KubernetesStepOptions? options = null, IReadOnlyDictionary<string, string?>? settings = null)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? Settings).Build();
		ServiceCollection services = new();
		_ = services.AddConnections(configuration);
		_ = services.AddSingleton(new GuardedConnectionType("kubernetes", ["Kubernetes/"]));
		_ = services.AddLogging(logging => logging.AddProvider(new Recorder(Logs)));
		_ = services.AddSingleton<IKubernetesSteps>(provider => new KubernetesSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			options ?? Allowing(),
			provider.GetService<ILogger<KubernetesSteps>>()));
		return services.BuildServiceProvider();
	}

	public void Dispose() => Server.Dispose();

	private static string Json(string status, JsonNode body) => LoopbackServer.Response(status, body.ToJsonString());

	private static string Status(string status, string reason, string message) =>
		Json(status, new JsonObject { ["kind"] = "Status", ["reason"] = reason, ["message"] = message });

	private static string Resources(params (string Name, string Kind, bool Namespaced)[] resources) => Json("200 OK", new JsonObject
	{
		["resources"] = new JsonArray([.. resources.Select(static entry => (JsonNode)new JsonObject
		{
			["name"] = entry.Name, ["kind"] = entry.Kind, ["namespaced"] = entry.Namespaced,
		})]),
	});

	private static void Merge(JsonObject into, JsonObject patch)
	{
		foreach ((string key, JsonNode? value) in patch)
		{
			if (value is JsonObject child && into[key] is JsonObject existing)
			{
				Merge(existing, child);
			}
			else if (value is JsonArray { Count: > 0 } list && into[key] is JsonArray old && old.OfType<JsonObject>().All(static entry => entry.ContainsKey("name")))
			{
				// Lists of named entries, such as containers, are merged by name
				foreach (JsonObject entry in list.OfType<JsonObject>())
				{
					if (old.OfType<JsonObject>().FirstOrDefault(other => (string?)other["name"] == (string?)entry["name"]) is { } match)
					{
						Merge(match, entry);
					}
					else
					{
						old.Add(entry.DeepClone());
					}
				}
			}
			else
			{
				into[key] = value?.DeepClone();
			}
		}
	}

	private string Answer(string request)
	{
		string[] line = request[..request.IndexOf("\r\n", StringComparison.Ordinal)].Split(' ');
		string method = line[0];
		string target = Uri.UnescapeDataString(line[1].TrimStart('/'));
		if (Override?.Invoke(method, target) is { } replaced)
		{
			return replaced;
		}

		string path = target.Split('?')[0];
		bool dryRun = target.Contains("dryRun=All", StringComparison.Ordinal);
		string body = request[(request.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..];
		switch (path)
		{
			case "version":
				return Json("200 OK", new JsonObject { ["gitVersion"] = "v1.0.0" });
			case "api/v1":
				return Resources(("pods", "Pod", true), ("pods/log", "Pod", true), ("configmaps", "ConfigMap", true), ("secrets", "Secret", true), ("namespaces", "Namespace", false));
			case "apis/apps/v1":
				return Resources(("deployments", "Deployment", true), ("daemonsets", "DaemonSet", true));
			case "apis/batch/v1":
				return Resources(("jobs", "Job", true));
			case "apis/example.com/v1":
				return Resources(("deployments", "Deployment", true));
			default:
				break;
		}

		if (path.EndsWith("/log", StringComparison.Ordinal))
		{
			return LoopbackServer.Response("200 OK", PodLog);
		}

		JsonObject? stored = Objects.TryGetValue(path, out string? text) ? JsonNode.Parse(text)!.AsObject() : null;
		if (method == "GET")
		{
			if (stored is not null)
			{
				return Json("200 OK", stored);
			}

			string[] parts = path.Split('/');
			bool collection = parts[^1] is "pods" or "configmaps" or "secrets" or "jobs" or "deployments";
			return collection
				? Json("200 OK", new JsonObject
				{
					["items"] = new JsonArray([.. Objects.Where(entry => entry.Key.StartsWith(path + "/", StringComparison.Ordinal))
						.OrderBy(static entry => entry.Key, StringComparer.Ordinal).Select(static entry => JsonNode.Parse(entry.Value))]),
				})
				: Status("404 Not Found", "NotFound", "not found");
		}

		if (method == "DELETE")
		{
			return Objects.TryRemove(path, out _) ? Json("200 OK", new JsonObject()) : Status("404 Not Found", "NotFound", "not found");
		}

		JsonObject sent = JsonNode.Parse(body)!.AsObject();
		if (method == "POST")
		{
			path = $"{path}/{sent["metadata"]!["name"]}";
			if (Objects.ContainsKey(path))
			{
				return Status("409 Conflict", "AlreadyExists", "exists");
			}

			stored = sent;
		}
		else
		{
			if ((string?)sent["metadata"]?["resourceVersion"] is { } version && version != (string?)stored?["metadata"]?["resourceVersion"])
			{
				return Status("409 Conflict", "Conflict", "the object has been modified");
			}

			stored ??= [];
			Merge(stored, sent);
		}

		if (!dryRun)
		{
			stored["metadata"] ??= new JsonObject();
			stored["metadata"]!["resourceVersion"] = Interlocked.Increment(ref _version).ToString(CultureInfo.InvariantCulture);
			Objects[path] = stored.ToJsonString();
		}

		return Json(method == "POST" ? "201 Created" : "200 OK", stored);
	}

	private sealed class Recorder(ConcurrentQueue<string> entries) : ILoggerProvider, ILogger
	{
		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
			entries.Enqueue(formatter(state, exception) + " " + exception);

		public void Dispose()
		{
			// Holds nothing to release
		}
	}
}
