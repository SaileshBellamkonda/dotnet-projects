// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>Judges what the options allow. Everything is refused unless a list names it, and it runs on parsed objects, never on text.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class KubernetesGuard
{
	private const int MOST_ITEMS = 5000;
	private const int MOST_LOG_LENGTH = 1024 * 1024;
	private const int LONGEST_NAME = 253;

	private const string DEFAULT_ACCOUNT = "default";

	// What the baseline level of Pod Security Standards takes for safe
	private static readonly string[] _seLinuxTypes = ["", "container_t", "container_init_t", "container_kvm_t", "container_engine_t"];
	private static readonly string[] _safeSysctls =
	[
		"kernel.shm_rmid_forced", "net.ipv4.ip_local_port_range", "net.ipv4.ip_unprivileged_port_start", "net.ipv4.tcp_syncookies", "net.ipv4.ping_group_range",
		"net.ipv4.ip_local_reserved_ports", "net.ipv4.tcp_keepalive_time", "net.ipv4.tcp_fin_timeout", "net.ipv4.tcp_keepalive_intvl", "net.ipv4.tcp_keepalive_probes",
	];

	// The annotations that set the profile of a pod before the fields did
	private static readonly string[] _profileAnnotations =
		["container.apparmor.security.beta.kubernetes.io/", "seccomp.security.alpha.kubernetes.io/", "container.seccomp.security.alpha.kubernetes.io/"];

	private static readonly string[] _verbs = ["Apply", "Get", "List", "Delete", "Scale", "Restart", "GetStatus", "CreateJob", "GetLogs"];

	// A property of one of these names refers to a secret, wherever it stands in a pod spec: env, envFrom, volumes, projections and CSI drivers
	private static readonly string[] _secretProperties = ["secretKeyRef", "secretRef", "nodePublishSecretRef", "imagePullSecrets", "secretName", "secret"];

	public static bool IsValid(KubernetesStepOptions options) =>
		options.AllowedClusters.Concat(options.AllowedNamespaces).All(static entry => !string.IsNullOrWhiteSpace(entry) && !entry.Contains('*', StringComparison.Ordinal))
		&& options.AllowedVerbs.All(static verb => _verbs.Contains(verb, StringComparer.Ordinal))
		&& options.AllowedKinds.All(IsGroupKind)
		&& options.AllowedServiceAccounts.All(static entry => entry.Split('/') is [string space, string account] && IsDnsName(space) && IsDnsName(account))
		&& options.MaxListItems is > 0 and <= MOST_ITEMS
		&& options.MaxLogLength is > 0 and <= MOST_LOG_LENGTH;

	public static void Require(KubernetesStepOptions options, string verb, string cluster)
	{
		if (!options.AllowedVerbs.Contains(verb, StringComparer.Ordinal))
		{
			throw KubernetesRefusal.Of($"Kubernetes/{verb} is not in AllowedVerbs.");
		}

		if (!options.AllowedClusters.Contains(cluster, StringComparer.OrdinalIgnoreCase))
		{
			throw KubernetesRefusal.Of($"Kubernetes/{verb}: the connection is not in AllowedClusters.");
		}
	}

	// The parts of a target end up in the path of a request, so each is held to the characters the API accepts
	public static KubernetesTarget Target(KubernetesStepOptions options, string? apiVersion, string? kind, string? namespaceName, string? name = null)
	{
		string[] parts = (apiVersion ?? string.Empty).Split('/');
		(string group, string version) = parts.Length switch
		{
			1 => ("core", parts[0]),
			2 when parts[0] != "core" && IsDnsName(parts[0]) => (parts[0], parts[1]),
			_ => (string.Empty, string.Empty),
		};

		if (group.Length == 0 || !IsDnsName(version) || kind is not { Length: > 0 and <= LONGEST_NAME } || !kind.All(char.IsAsciiLetterOrDigit))
		{
			throw KubernetesRefusal.Of("The API version or the kind cannot be used.");
		}

		KubernetesTarget target = new() { Group = group, Version = version, Kind = kind, Namespace = namespaceName, Name = name };
		if (kind.EndsWith("List", StringComparison.Ordinal))
		{
			throw KubernetesRefusal.Of($"The kind '{target.GroupKind}' is refused: a list is not one object.");
		}

		if (!options.AllowedKinds.Contains(target.GroupKind, StringComparer.Ordinal))
		{
			throw KubernetesRefusal.Of($"The kind '{target.GroupKind}' is not in AllowedKinds.");
		}

		if (namespaceName is not null && (!IsDnsName(namespaceName) || !options.AllowedNamespaces.Contains(namespaceName, StringComparer.Ordinal)))
		{
			throw KubernetesRefusal.Of("The namespace is not in AllowedNamespaces.");
		}

		if (name is not null)
		{
			RequireName(name);
		}

		return target;
	}

	public static void RequireName(string name)
	{
		if (name.Length is 0 or > LONGEST_NAME || name is "." or ".."
			|| !name.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '.' or '_' or ':'))
		{
			throw KubernetesRefusal.Of("The name of the object cannot be used.");
		}
	}

	/// <summary>Refuses an object with a pod template that reaches the host, a secret or the token of an account, unless the options allow it.</summary>
	/// <param name="options">What is allowed.</param>
	/// <param name="item">The object.</param>
	/// <param name="namespaceName">The namespace of the object, or <see langword="null"/>.</param>
	/// <param name="complete">
	/// Whether this is the object as the server would keep it. A part of a manifest says nothing about the token, so only then has a pod to say that it
	/// takes none.
	/// </param>
	public static void Workload(KubernetesStepOptions options, JsonObject item, string? namespaceName, bool complete)
	{
		string? kind = Text(item["kind"]);
		if (!options.AllowPrivilegedPods)
		{
			// A volume of the host or of a node, which a claim of an allowed namespace could then bind
			if (kind == "PersistentVolume" && item["spec"] is JsonObject volume && (volume["local"] is not null || volume["hostPath"] is not null))
			{
				throw KubernetesRefusal.Of("The object is refused: it is a volume of a path on a node, and AllowPrivilegedPods is off.");
			}

			// The rest of the metadata is text of the author
			Privileges("annotations", (item["metadata"] as JsonObject)?["annotations"]);
		}

		foreach (KeyValuePair<string, JsonNode?> property in item)
		{
			// Texts of the author, not a shape the cluster runs
			if (property.Key == "metadata" || (kind is "ConfigMap" or "Secret" && property.Key is "data" or "stringData" or "binaryData"))
			{
				continue;
			}

			if (!options.AllowPrivilegedPods)
			{
				Privileges(property.Key, property.Value);
			}

			if (!options.AllowSecretReferences)
			{
				Secrets(property.Value, inPod: false);
			}

			Accounts(options, property.Value, namespaceName, complete);
		}
	}

	// A pod runs as the account it names, and with a token of it that a job can print or use. The token needs the account to be allowed.
	private static void Accounts(KubernetesStepOptions options, JsonNode? node, string? namespaceName, bool complete)
	{
		if (node is JsonArray list)
		{
			foreach (JsonNode? entry in list)
			{
				Accounts(options, entry, namespaceName, complete);
			}
		}

		if (node is not JsonObject item)
		{
			return;
		}

		bool Listed(string account) => options.AllowedServiceAccounts.Contains($"{namespaceName}/{account}", StringComparer.Ordinal);

		// Both spellings, since the server reads the older one where the newer one is missing
		string[] named = [.. new[] { Text(item["serviceAccountName"]), Text(item["serviceAccount"]) }.OfType<string>().Where(static name => name.Length > 0)];
		if (named.Any(name => name != DEFAULT_ACCOUNT && !Listed(name)))
		{
			throw KubernetesRefusal.Of("The object is refused: it names a service account that is not in AllowedServiceAccounts.");
		}

		bool containers = item.ContainsKey("containers");
		if ((containers || item.ContainsKey("initContainers") || item.ContainsKey("volumes") || item.ContainsKey("automountServiceAccountToken"))
			&& !Listed(named.Length > 0 ? named[0] : DEFAULT_ACCOUNT))
		{
			JsonNode? mount = item["automountServiceAccountToken"];
			if (mount is null ? complete && containers : IsNotFalse(mount))
			{
				throw KubernetesRefusal.Of(
					"The object is refused: its pod would get the token of its service account. Set automountServiceAccountToken to false, or allow the account in AllowedServiceAccounts.");
			}

			if (HasProperty(item["volumes"], "serviceAccountToken"))
			{
				throw KubernetesRefusal.Of("The object is refused: it projects a token of a service account that is not in AllowedServiceAccounts.");
			}
		}

		foreach (KeyValuePair<string, JsonNode?> property in item)
		{
			// The metadata of a template names no account
			if (property.Key != "metadata")
			{
				Accounts(options, property.Value, namespaceName, complete);
			}
		}
	}

	private static bool HasProperty(JsonNode? node, string name) => node switch
	{
		JsonArray list => list.Any(entry => HasProperty(entry, name)),
		JsonObject item => item.ContainsKey(name) || item.Any(property => HasProperty(property.Value, name)),
		_ => false,
	};

	private static void Privileges(string key, JsonNode? value)
	{
		string? found = key switch
		{
			"hostPath" when value is not null => "a hostPath volume",
			"privileged" or "hostNetwork" or "hostPID" or "hostIPC" or "hostProcess" when IsNotFalse(value) => key,
			"capabilities" when value is JsonObject capabilities && capabilities["add"] is JsonArray { Count: > 0 } => "added capabilities",
			"procMount" when Text(value) is { } mount && mount != "Default" => key,
			"seccompProfile" or "appArmorProfile" when value is JsonObject profile && Text(profile["type"]) == "Unconfined" => "an unconfined " + key,
			"seLinuxOptions" when value is JsonObject labels && (labels["user"] is not null || labels["role"] is not null
				|| (labels["type"] is { } type && !_seLinuxTypes.Contains(Text(type), StringComparer.Ordinal))) => "custom SELinux options",
			"sysctls" when value is JsonArray sysctls && sysctls.Any(static entry => !_safeSysctls.Contains(Text((entry as JsonObject)?["name"]), StringComparer.Ordinal))
				=> "a sysctl that is not safe",
			"hostPort" when value is not null && value.ToJsonString() != "0" => "a port of the host",
			_ when _profileAnnotations.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal)) && Text(value) == "unconfined" => "an unconfined profile",
			_ => null,
		};
		if (found is not null)
		{
			throw KubernetesRefusal.Of($"The object is refused: it asks for {found}, and AllowPrivilegedPods is off.");
		}

		switch (value)
		{
			case JsonObject child:
				foreach (KeyValuePair<string, JsonNode?> property in child)
				{
					Privileges(property.Key, property.Value);
				}

				break;
			case JsonArray list:
				foreach (JsonNode? entry in list)
				{
					Privileges(string.Empty, entry);
				}

				break;
			default:
				break;
		}
	}

	// A pod spec is told by its members, so that a template of any kind is judged, also one of a custom resource
	private static void Secrets(JsonNode? node, bool inPod)
	{
		if (node is JsonArray list)
		{
			foreach (JsonNode? entry in list)
			{
				Secrets(entry, inPod);
			}
		}
		else if (node is JsonObject item)
		{
			inPod = inPod || item.ContainsKey("containers") || item.ContainsKey("initContainers") || item.ContainsKey("ephemeralContainers")
				|| item.ContainsKey("volumes") || item.ContainsKey("imagePullSecrets");
			foreach (KeyValuePair<string, JsonNode?> property in item)
			{
				if (inPod && property.Value is not null && property.Value is not JsonArray { Count: 0 }
					&& _secretProperties.Contains(property.Key, StringComparer.Ordinal))
				{
					throw KubernetesRefusal.Of($"The object is refused: it refers to a secret through {property.Key}, and AllowSecretReferences is off.");
				}

				Secrets(property.Value, inPod);
			}
		}
	}

	// Anything but false is taken as set: a text such as "yes" is refused here and not left to the server
	private static bool IsNotFalse(JsonNode? value) => value is not null && value.GetValueKind() != JsonValueKind.False;

	private static string? Text(JsonNode? value) => value is JsonValue text && text.TryGetValue(out string? result) ? result : null;

	private static bool IsGroupKind(string entry)
	{
		string[] parts = entry.Split('/');
		return parts.Length == 2 && IsDnsName(parts[0]) && parts[1].Length > 0 && parts[1].All(char.IsAsciiLetterOrDigit)
			&& !parts[1].EndsWith("List", StringComparison.Ordinal);
	}

	private static bool IsDnsName(string value) =>
		value.Length is > 0 and <= LONGEST_NAME && char.IsAsciiLetterOrDigit(value[0]) && char.IsAsciiLetterOrDigit(value[^1])
		&& value.All(static character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '-' or '.');
}
