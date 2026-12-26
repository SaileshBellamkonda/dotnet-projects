#nullable enable

using System.Linq;
using System.Text.Json;

using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Runtimes.Wslc;

/// <summary>
/// Reads the JSON the <c>wslc</c> command prints.
/// </summary>
/// <remarks>Images, networks and volumes are printed as Docker prints them, so <see cref="DockerJson" /> reads their elements.</remarks>
internal static class WslcJson
{
	// wslc does not report a registry; unqualified image names resolve to Docker Hub.
	private const string DefaultRegistry = "https://index.docker.io/v1/";

	/// <summary>
	/// Splits the array an <c>inspect</c> command prints into its objects.
	/// </summary>
	/// <param name="json">The JSON array.</param>
	/// <returns>The JSON of each object.</returns>
	public static string[] Elements(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);

		return [.. document.RootElement.EnumerateArray().Select(static element => element.GetRawText())];
	}

	/// <summary>
	/// Reads the facts about the engine.
	/// </summary>
	/// <param name="json">The JSON object of <c>wslc info</c>.</param>
	/// <returns>The facts.</returns>
	public static Models.SystemInfoResponse ParseInfo(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement? client = DockerJson.Object(document.RootElement, "Client");
		JsonElement? server = DockerJson.Object(document.RootElement, "Server");

		return new Models.SystemInfoResponse
		{
			IndexServerAddress = DefaultRegistry,
			ServerVersion = DockerJson.String(server, "SessionManagerVersion"),
			KernelVersion = DockerJson.String(client, "KernelVersion"),
			Labels = [],
		};
	}

	/// <summary>
	/// Reads the version of the engine.
	/// </summary>
	/// <param name="json">The JSON object of <c>wslc version</c>.</param>
	/// <returns>The version; <c>wslc</c> has no API version, so its own version stands for it.</returns>
	public static Models.VersionResponse ParseVersion(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);

		return new Models.VersionResponse
		{
			APIVersion = DockerJson.String(DockerJson.Object(document.RootElement, "Client"), "Version"),
			Os = "linux",
		};
	}
}
