#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// Reads the JSON that <c>docker container inspect</c> prints for one container.
/// </summary>
internal static class DockerContainerJson
{
	/// <summary>
	/// Reads an inspected container.
	/// </summary>
	/// <param name="json">The JSON object.</param>
	/// <returns>The container.</returns>
	public static Models.ContainerInspectResponse ParseInspect(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement root = document.RootElement;
		JsonElement? state = Object(root, "State");
		JsonElement? health = Object(state, "Health");
		JsonElement? network = Object(root, "NetworkSettings");

		return new Models.ContainerInspectResponse
		{
			ID = String(root, "Id"),
			Name = String(root, "Name"),
			Created = root.TryGetProperty("Created", out JsonElement created) ? created.GetDateTime() : default,
			State = state is null
				? null
				: new Models.State
				{
					Status = String(state, "Status"),
					StartedAt = String(state, "StartedAt"),
					FinishedAt = String(state, "FinishedAt"),
					Health = health is { } value
						? new Models.Health { Status = String(value, "Status"), FailingStreak = value.GetProperty("FailingStreak").GetInt64() }
						: null,
				},
			NetworkSettings = network is null ? null : new Models.NetworkSettings { Ports = Ports(network), Networks = Networks(network) },
		};
	}

	/// <summary>
	/// Reads an inspected container as an entry of a list.
	/// </summary>
	/// <param name="json">The JSON object.</param>
	/// <returns>The entry.</returns>
	public static Models.ContainerListResponse ParseListEntry(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement root = document.RootElement;
		JsonElement? config = Object(root, "Config");

		return new Models.ContainerListResponse
		{
			ID = String(root, "Id"),
			Image = String(config, "Image"),
			Labels = Object(config, "Labels")?.EnumerateObject().ToDictionary(label => label.Name, label => label.Value.GetString() ?? string.Empty, StringComparer.Ordinal)
				?? new Dictionary<string, string>(StringComparer.Ordinal),
			NetworkSettings = new Models.NetworkSettingsSummary { Networks = Networks(Object(root, "NetworkSettings")) },
		};
	}

	private static Dictionary<string, IList<Models.PortBinding>> Ports(JsonElement? network)
	{
		Dictionary<string, IList<Models.PortBinding>> ports = new(StringComparer.Ordinal);

		foreach (JsonProperty port in Object(network, "Ports")?.EnumerateObject() ?? default(JsonElement.ObjectEnumerator))
		{
			// An exposed port that is not published has no bindings.
			ports[port.Name] = port.Value.ValueKind == JsonValueKind.Array
				? [.. port.Value.EnumerateArray().Select(static binding => new Models.PortBinding { HostIP = String(binding, "HostIp"), HostPort = String(binding, "HostPort") })]
				: null!; // The model holds null for it, as the Engine API does.
		}

		return ports;
	}

	private static Dictionary<string, Models.EndpointSettings> Networks(JsonElement? network)
	{
		Dictionary<string, Models.EndpointSettings> networks = new(StringComparer.Ordinal);

		foreach (JsonProperty endpoint in Object(network, "Networks")?.EnumerateObject() ?? default(JsonElement.ObjectEnumerator))
		{
			networks[endpoint.Name] = new Models.EndpointSettings
			{
				IPAddress = String(endpoint.Value, "IPAddress"),
				MacAddress = String(endpoint.Value, "MacAddress"),
				Gateway = String(endpoint.Value, "Gateway"),
				Aliases = endpoint.Value.TryGetProperty("Aliases", out JsonElement aliases) && aliases.ValueKind == JsonValueKind.Array
					? [.. aliases.EnumerateArray().Select(static alias => alias.GetString()!)] // The engine lists names only.
					: null,
			};
		}

		return networks;
	}

	private static JsonElement? Object(JsonElement? element, string name)
		=> element is { } parent && parent.TryGetProperty(name, out JsonElement child) && child.ValueKind == JsonValueKind.Object ? child : null;

	private static string? String(JsonElement? element, string name)
		=> element is { } parent && parent.TryGetProperty(name, out JsonElement child) && child.ValueKind == JsonValueKind.String ? child.GetString() : null;
}
