#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// Reads the JSON the <c>docker</c> command prints with <c>--format {{json .}}</c>.
/// </summary>
internal static class DockerJson
{
	/// <summary>
	/// Reads an inspected image.
	/// </summary>
	/// <param name="json">The JSON object.</param>
	/// <returns>The image.</returns>
	public static Models.ImageInspectResponse ParseImage(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement root = document.RootElement;

		return new Models.ImageInspectResponse
		{
			ID = String(root, "Id"),
			RepoTags = Strings(root, "RepoTags"),
			// wslc writes an empty text for an image that records no creation time.
			Created = root.TryGetProperty("Created", out JsonElement created) && created.ValueKind == JsonValueKind.String && created.TryGetDateTime(out DateTime time) ? time : null,
			Os = String(root, "Os"),
			Architecture = String(root, "Architecture"),
			Config = new Models.DockerOCIImageConfig { Labels = Map(Object(root, "Config"), "Labels") },
		};
	}

	/// <summary>
	/// Reads an inspected image as an entry of a list.
	/// </summary>
	/// <param name="json">The JSON object.</param>
	/// <returns>The entry.</returns>
	public static Models.ImagesListResponse ParseImageEntry(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement root = document.RootElement;

		return new Models.ImagesListResponse { ID = String(root, "Id"), RepoTags = Strings(root, "RepoTags") };
	}

	/// <summary>
	/// Reads an inspected network.
	/// </summary>
	/// <param name="json">The JSON object.</param>
	/// <returns>The network.</returns>
	public static Models.NetworkResponse ParseNetwork(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement root = document.RootElement;

		return new Models.NetworkResponse
		{
			ID = String(root, "Id"),
			Name = String(root, "Name"),
			Options = Map(root, "Options"),
			Labels = Map(root, "Labels"),
		};
	}

	/// <summary>
	/// Reads an inspected volume.
	/// </summary>
	/// <param name="json">The JSON object.</param>
	/// <returns>The volume.</returns>
	public static Models.VolumeResponse ParseVolume(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement root = document.RootElement;

		return new Models.VolumeResponse { Name = String(root, "Name"), Labels = Map(root, "Labels") };
	}

	/// <summary>
	/// Reads the facts about the engine.
	/// </summary>
	/// <param name="json">The JSON object of <c>docker info</c>.</param>
	/// <returns>The facts.</returns>
	public static Models.SystemInfoResponse ParseInfo(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement root = document.RootElement;

		return new Models.SystemInfoResponse
		{
			IndexServerAddress = String(root, "IndexServerAddress"),
			ServerVersion = String(root, "ServerVersion"),
			KernelVersion = String(root, "KernelVersion"),
			OperatingSystem = String(root, "OperatingSystem"),
			MemTotal = root.TryGetProperty("MemTotal", out JsonElement memory) && memory.ValueKind == JsonValueKind.Number ? memory.GetInt64() : null,
			Labels = Strings(root, "Labels"),
		};
	}

	/// <summary>
	/// Reads the version of the engine.
	/// </summary>
	/// <param name="json">The JSON object of <c>docker version</c>.</param>
	/// <returns>The version of the server part.</returns>
	public static Models.VersionResponse ParseVersion(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement? server = Object(document.RootElement, "Server");

		return new Models.VersionResponse
		{
			APIVersion = String(server, "ApiVersion"),
			Os = String(server, "Os"),
			Arch = String(server, "Arch"),
		};
	}

	/// <summary>
	/// Gets an object property.
	/// </summary>
	/// <param name="element">The parent, or <see langword="null" />.</param>
	/// <param name="name">The property name.</param>
	/// <returns>The object, or <see langword="null" />.</returns>
	public static JsonElement? Object(JsonElement? element, string name)
		=> element is { } parent && parent.TryGetProperty(name, out JsonElement child) && child.ValueKind == JsonValueKind.Object ? child : null;

	/// <summary>
	/// Gets a string property.
	/// </summary>
	/// <param name="element">The parent, or <see langword="null" />.</param>
	/// <param name="name">The property name.</param>
	/// <returns>The string, or <see langword="null" />.</returns>
	public static string? String(JsonElement? element, string name)
		=> element is { } parent && parent.TryGetProperty(name, out JsonElement child) && child.ValueKind == JsonValueKind.String ? child.GetString() : null;

	/// <summary>
	/// Gets a property that holds strings by name.
	/// </summary>
	/// <param name="element">The parent, or <see langword="null" />.</param>
	/// <param name="name">The property name.</param>
	/// <returns>The entries; empty when the property is missing.</returns>
	public static Dictionary<string, string> Map(JsonElement? element, string name)
		=> Object(element, name)?.EnumerateObject().ToDictionary(entry => entry.Name, entry => entry.Value.GetString() ?? string.Empty, StringComparer.Ordinal)
			?? new Dictionary<string, string>(StringComparer.Ordinal);

	private static List<string> Strings(JsonElement element, string name)
		=> element.TryGetProperty(name, out JsonElement array) && array.ValueKind == JsonValueKind.Array
			? [.. array.EnumerateArray().Select(static item => item.GetString() ?? string.Empty)]
			: [];
}
