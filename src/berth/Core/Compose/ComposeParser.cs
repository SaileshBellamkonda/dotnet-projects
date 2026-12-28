#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace GoldBull.Berth.Compose;

/// <summary>
/// Reads the model that <c>docker compose config --no-path-resolution --format json</c> writes.
/// </summary>
/// <remarks>
/// Every key that the model does not hold fails by its path, so that nothing of a file is left out without notice. Keys
/// that start with <c>x-</c> are extensions, which compose itself ignores.
/// </remarks>
internal static class ComposeParser
{
	/// <summary>
	/// Reads a project.
	/// </summary>
	/// <param name="json">The output of <c>config</c>.</param>
	/// <param name="projectDirectory">The folder that relative bind sources start from.</param>
	/// <returns>The project.</returns>
	/// <exception cref="NotSupportedException">The project uses a key or a value that is not supported.</exception>
	/// <exception cref="JsonException">The output is not JSON.</exception>
	public static ComposeProject Parse(string json, string projectDirectory)
	{
		ArgumentNullException.ThrowIfNull(json);
		ArgumentException.ThrowIfNullOrEmpty(projectDirectory);

		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement root = document.RootElement;

		Check(root, string.Empty, "name", "services", "networks", "volumes");

		return new ComposeProject(
			Text(root, "name") ?? string.Empty,
			Members(root, "services").ToDictionary(
				static service => service.Name,
				service => ParseService(service.Name, service.Value, projectDirectory),
				StringComparer.Ordinal),
			Resources(root, "networks"),
			Resources(root, "volumes"));
	}

	private static Dictionary<string, ComposeResource> Resources(JsonElement root, string section)
	{
		Dictionary<string, ComposeResource> resources = new(StringComparer.Ordinal);

		foreach (JsonProperty resource in Members(root, section))
		{
			string path = $"{section}.{resource.Name}";

			Check(resource.Value, path, "name", "external", "driver", "driver_opts", "labels", "ipam");

			// Compose writes an empty "ipam" for every network.
			if (Member(resource.Value, "ipam") is { } ipam)
			{
				Check(ipam, $"{path}.ipam");
			}

			resources.Add(resource.Name, new ComposeResource(
				Text(resource.Value, "name") ?? resource.Name,
				Flag(resource.Value, "external"),
				Text(resource.Value, "driver"),
				Map(resource.Value, "driver_opts"),
				Map(resource.Value, "labels")));
		}

		return resources;
	}

	private static ComposeService ParseService(string name, JsonElement service, string projectDirectory)
	{
		string path = $"services.{name}";

		Check(service, path, "image", "platform", "command", "entrypoint", "environment", "ports", "expose", "volumes", "networks", "depends_on", "healthcheck", "labels", "restart", "user", "working_dir", "cap_add", "tmpfs", "hostname");

		string? platform = Text(service, "platform");

		return new ComposeService
		{
			Name = name,
			Image = Text(service, "image") ?? throw new NotSupportedException($"The compose service '{name}' names no image; building one is not supported."),
			Platform = ParsePlatform(platform, path),
			PlatformName = platform,
			Command = Strings(service, "command"),
			Entrypoint = Strings(service, "entrypoint"),
			Environment = Map(service, "environment"),
			Ports = [.. Items(service, "ports").Select(port => ParsePort(port, $"{path}.ports"))],
			Expose = [.. Items(service, "expose").SelectMany(port => ParseExposed(Value(port), $"{path}.expose"))],
			Mounts = [.. Items(service, "volumes").Select(mount => ParseMount(mount, $"{path}.volumes", projectDirectory))],
			Networks = Members(service, "networks").ToDictionary(
				static network => network.Name,
				network => ParseAliases(network.Value, $"{path}.networks.{network.Name}"),
				StringComparer.Ordinal),
			DependsOn = Members(service, "depends_on").ToDictionary(
				static dependency => dependency.Name,
				dependency => ParseDependency(dependency.Value, $"{path}.depends_on.{dependency.Name}"),
				StringComparer.Ordinal),
			HealthCheck = Member(service, "healthcheck") is { } check ? ParseHealthCheck(check, $"{path}.healthcheck") : null,
			Labels = Map(service, "labels"),
			Restart = Text(service, "restart"),
			User = Text(service, "user"),
			WorkingDirectory = Text(service, "working_dir"),
			AddedCapabilities = Strings(service, "cap_add") ?? [],
			TemporaryFileSystems = Strings(service, "tmpfs") ?? [],
			Hostname = Text(service, "hostname"),
		};
	}

	private static ComposePlatform ParsePlatform(string? platform, string path)
		=> platform?.Split('/')[0] switch
		{
			null or "" or "linux" => ComposePlatform.Linux,
			"windows" => ComposePlatform.Windows,
			_ => throw Unsupported($"{path}.platform", platform),
		};

	private static ComposePort ParsePort(JsonElement port, string path)
	{
		// "mode" concerns swarm only; "name" and "app_protocol" only describe the port.
		Check(port, path, "mode", "target", "published", "host_ip", "protocol", "name", "app_protocol");

		string? published = Text(port, "published");

		return new ComposePort(
			Port(Text(port, "target"), $"{path}.target"),
			Text(port, "protocol") ?? "tcp",
			string.IsNullOrEmpty(published) ? null : Port(published, $"{path}.published"),
			Text(port, "host_ip"));
	}

	private static IEnumerable<ComposePort> ParseExposed(string exposed, string path)
	{
		string[] parts = exposed.Split('/', 2);
		string[] range = parts[0].Split('-', 2);
		ushort first = Port(range[0], path);
		ushort last = Port(range[^1], path);

		for (int port = first; port <= last; port++)
		{
			yield return new ComposePort((ushort)port, parts.Length > 1 ? parts[1] : "tcp");
		}
	}

	private static ushort Port(string? value, string path)
		=> ushort.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ushort port) && port > 0
			? port
			: throw Unsupported(path, value);

	private static ComposeMount ParseMount(JsonElement mount, string path, string projectDirectory)
	{
		Check(mount, path, "type", "source", "target", "read_only", "consistency", "bind", "volume", "tmpfs");

		string type = Text(mount, "type") ?? "volume";
		string? source = Text(mount, "source");
		long? size = null;
		long? mode = null;

		if (type is not ("bind" or "volume" or "tmpfs"))
		{
			throw Unsupported($"{path}.type", type);
		}

		if (Member(mount, "bind") is { } bind)
		{
			// The engine creates a missing source and relabels for SELinux by its own rules.
			Check(bind, $"{path}.bind", "create_host_path", "selinux");
		}

		if (Member(mount, "volume") is { } volume)
		{
			Check(volume, $"{path}.volume");
		}

		if (Member(mount, "tmpfs") is { } tmpfs)
		{
			Check(tmpfs, $"{path}.tmpfs", "size", "mode");
			size = Number(tmpfs, "size", $"{path}.tmpfs.size");
			mode = Number(tmpfs, "mode", $"{path}.tmpfs.mode");
		}

		if (type == "bind" && source is not null)
		{
			source = FullPath(source, projectDirectory);
		}

		return new ComposeMount(
			type,
			source,
			Text(mount, "target") ?? throw Unsupported($"{path}.target", null),
			Flag(mount, "read_only"),
			size,
			mode);
	}

	// Only the two relative forms of compose are resolved: an absolute path, also one of Windows, stays as written.
	private static string FullPath(string source, string projectDirectory)
	{
		if (source == "~" || source.StartsWith("~/", StringComparison.Ordinal) || source.StartsWith("~\\", StringComparison.Ordinal))
		{
			return Path.GetFullPath(Path.Join(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), source[1..]));
		}

		return source.StartsWith('.') ? Path.GetFullPath(source, Path.GetFullPath(projectDirectory)) : source;
	}

	private static IReadOnlyList<string> ParseAliases(JsonElement network, string path)
	{
		if (network.ValueKind == JsonValueKind.Null)
		{
			return [];
		}

		Check(network, path, "aliases");

		return Strings(network, "aliases") ?? [];
	}

	private static ComposeDependency ParseDependency(JsonElement dependency, string path)
	{
		Check(dependency, path, "condition", "required", "restart");

		// "restart" asks to restart the service after an update of the dependency, which does not happen here.
		ComposeCondition condition = Text(dependency, "condition") switch
		{
			null or "service_started" => ComposeCondition.Started,
			"service_healthy" => ComposeCondition.Healthy,
			"service_completed_successfully" => ComposeCondition.CompletedSuccessfully,
			_ => throw Unsupported($"{path}.condition", Text(dependency, "condition")),
		};

		return new ComposeDependency(condition, Member(dependency, "required") is not { ValueKind: JsonValueKind.False });
	}

	private static ComposeHealthCheck ParseHealthCheck(JsonElement check, string path)
	{
		Check(check, path, "test", "interval", "timeout", "start_period", "retries", "disable");

		IReadOnlyList<string> test = Strings(check, "test") ?? [];
		bool disabled = Flag(check, "disable") || test is ["NONE"];

		return new ComposeHealthCheck(
			disabled,
			disabled ? [] : test,
			Duration(check, "interval", path),
			Duration(check, "timeout", path),
			Duration(check, "start_period", path),
			(int?)Number(check, "retries", $"{path}.retries"));
	}

	// A duration as Go writes it, such as "1m30s" or "500ms".
	private static TimeSpan? Duration(JsonElement parent, string name, string path)
	{
		if (Text(parent, name) is not { } text)
		{
			return null;
		}

		double milliseconds = 0;
		int index = 0;

		while (index < text.Length)
		{
			int start = index;

			while (index < text.Length && (char.IsAsciiDigit(text[index]) || text[index] == '.'))
			{
				index++;
			}

			int unitStart = index;

			while (index < text.Length && !char.IsAsciiDigit(text[index]) && text[index] != '.')
			{
				index++;
			}

			double factor = text[unitStart..index] switch
			{
				"h" => 3_600_000,
				"m" => 60_000,
				"s" => 1000,
				"ms" => 1,
				"us" or "µs" => 0.001,
				"ns" => 0.000_001,
				_ => throw Unsupported($"{path}.{name}", text),
			};

			milliseconds += double.TryParse(text.AsSpan(start, unitStart - start), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value)
				? value * factor
				: throw Unsupported($"{path}.{name}", text);
		}

		return TimeSpan.FromMilliseconds(milliseconds);
	}

	private static void Check(JsonElement element, string path, params ReadOnlySpan<string> supported)
	{
		if (element.ValueKind != JsonValueKind.Object)
		{
			return;
		}

		foreach (JsonProperty property in element.EnumerateObject())
		{
			if (!property.Name.StartsWith("x-", StringComparison.Ordinal) && !supported.Contains(property.Name))
			{
				string key = path.Length == 0 ? property.Name : $"{path}.{property.Name}";
				throw new NotSupportedException($"The compose key '{key}' is not supported.");
			}
		}
	}

	private static NotSupportedException Unsupported(string path, string? value)
		=> new($"The value '{value}' of the compose key '{path}' is not supported.");

	private static JsonElement? Member(JsonElement parent, string name)
		=> parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out JsonElement child) && child.ValueKind != JsonValueKind.Null
			? child
			: null;

	private static IEnumerable<JsonProperty> Members(JsonElement parent, string name)
		=> Member(parent, name) is { } child ? child.EnumerateObject() : Enumerable.Empty<JsonProperty>();

	private static IEnumerable<JsonElement> Items(JsonElement parent, string name)
		=> Member(parent, name) is { } child ? child.EnumerateArray() : Enumerable.Empty<JsonElement>();

	// "config" writes "$" as "$$", so that its output can be read as a compose file again.
	private static string Value(JsonElement element)
		=> (element.ValueKind == JsonValueKind.String ? element.GetString()! : element.GetRawText()).Replace("$$", "$", StringComparison.Ordinal);

	private static string? Text(JsonElement parent, string name)
		=> Member(parent, name) is { } child ? Value(child) : null;

	private static bool Flag(JsonElement parent, string name)
		=> Member(parent, name) is { ValueKind: JsonValueKind.True };

	private static long? Number(JsonElement parent, string name, string path)
		=> Text(parent, name) is not { } text
			? null
			: long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long number) ? number : throw Unsupported(path, text);

	private static IReadOnlyList<string>? Strings(JsonElement parent, string name)
		=> Member(parent, name) is { } child ? [.. child.EnumerateArray().Select(Value)] : null;

	// A null value stands for a variable that the environment of "config" does not set, which the container does not get.
	private static Dictionary<string, string> Map(JsonElement parent, string name)
		=> Members(parent, name)
			.Where(static property => property.Value.ValueKind != JsonValueKind.Null)
			.ToDictionary(
				static property => property.Name.Replace("$$", "$", StringComparison.Ordinal),
				static property => Value(property.Value),
				StringComparer.Ordinal);
}
