namespace GoldBull.ContainerRuntimes.Docker;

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
		JsonElement? state = DockerJson.Object(root, "State");
		JsonElement? health = DockerJson.Object(state, "Health");
		JsonElement? network = DockerJson.Object(root, "NetworkSettings");
		JsonElement? config = DockerJson.Object(root, "Config");

		return new Models.ContainerInspectResponse
		{
			Config = config is null
				? null
				: new Models.ContainerConfig { Env = Strings(config.Value, "Env"), Labels = DockerJson.Map(config, "Labels") },
			HostConfig = new Models.HostConfig { AutoRemove = DockerJson.Object(root, "HostConfig") is { } host && host.TryGetProperty("AutoRemove", out JsonElement autoRemove) && autoRemove.ValueKind == JsonValueKind.True },
			ID = DockerJson.String(root, "Id"),
			Name = DockerJson.String(root, "Name"),
			Created = root.TryGetProperty("Created", out JsonElement created) ? created.GetDateTime() : default,
			State = state is null
				? null
				: new Models.State
				{
					Status = DockerJson.String(state, "Status"),
					StartedAt = DockerJson.String(state, "StartedAt"),
					FinishedAt = DockerJson.String(state, "FinishedAt"),
					Health = health is { } value
						? new Models.Health { Status = DockerJson.String(value, "Status"), FailingStreak = value.GetProperty("FailingStreak").GetInt64() }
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
		JsonElement? config = DockerJson.Object(root, "Config");

		return new Models.ContainerListResponse
		{
			ID = DockerJson.String(root, "Id"),
			Image = DockerJson.String(config, "Image"),
			Labels = DockerJson.Map(config, "Labels"),
			State = DockerJson.String(DockerJson.Object(root, "State"), "Status"),
			NetworkSettings = new Models.NetworkSettingsSummary { Networks = Networks(DockerJson.Object(root, "NetworkSettings")) },
		};
	}

	private static List<string>? Strings(JsonElement element, string name)
		=> element.TryGetProperty(name, out JsonElement values) && values.ValueKind == JsonValueKind.Array
			? [.. values.EnumerateArray().Select(static value => value.GetString()!)]
			: null;

	private static Dictionary<string, IList<Models.PortBinding>> Ports(JsonElement? network)
	{
		Dictionary<string, IList<Models.PortBinding>> ports = new(StringComparer.Ordinal);

		foreach (JsonProperty port in DockerJson.Object(network, "Ports")?.EnumerateObject() ?? default)
		{
			// An exposed port that is not published has no bindings.
			ports[port.Name] = port.Value.ValueKind == JsonValueKind.Array
				? [.. port.Value.EnumerateArray().Select(static binding => new Models.PortBinding { HostIP = DockerJson.String(binding, "HostIp"), HostPort = DockerJson.String(binding, "HostPort") })]
				: null!; // The model holds null for it, as the Engine API does.
		}

		return ports;
	}

	private static Dictionary<string, Models.EndpointSettings> Networks(JsonElement? network)
	{
		Dictionary<string, Models.EndpointSettings> networks = new(StringComparer.Ordinal);

		foreach (JsonProperty endpoint in DockerJson.Object(network, "Networks")?.EnumerateObject() ?? default)
		{
			networks[endpoint.Name] = new Models.EndpointSettings
			{
				IPAddress = DockerJson.String(endpoint.Value, "IPAddress"),
				MacAddress = DockerJson.String(endpoint.Value, "MacAddress"),
				Gateway = DockerJson.String(endpoint.Value, "Gateway"),
				Aliases = endpoint.Value.TryGetProperty("Aliases", out JsonElement aliases) && aliases.ValueKind == JsonValueKind.Array
					? [.. aliases.EnumerateArray().Select(static alias => alias.GetString()!)] // The engine lists names only.
					: null,
			};
		}

		return networks;
	}
}
