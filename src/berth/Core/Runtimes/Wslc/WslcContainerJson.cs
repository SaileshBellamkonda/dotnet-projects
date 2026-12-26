#nullable enable

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Runtimes.Wslc;

/// <summary>
/// Reads the JSON that <c>wslc inspect</c> prints.
/// </summary>
/// <remarks>
/// The shape is the Docker one, except that the published ports are at the top level and that auto-removal is not
/// reported. Lists are read from <c>inspect</c> as well: <c>wslc list</c> joins the labels with commas, although their
/// values may hold commas.
/// </remarks>
internal static class WslcContainerJson
{
	/// <summary>
	/// The label that records auto-removal, which <c>wslc inspect</c> leaves out.
	/// </summary>
	public const string AutoRemoveLabel = TestcontainersClient.TestcontainersLabel + ".auto-remove";

	/// <summary>
	/// Reads one inspected container.
	/// </summary>
	/// <param name="json">The JSON array of <c>wslc inspect</c> for one container.</param>
	/// <returns>The container.</returns>
	public static Models.ContainerInspectResponse ParseInspect(string json)
	{
		JsonObject container = JsonNode.Parse(json)!.AsArray().Single()!.AsObject();

		if (container["NetworkSettings"] is not JsonObject network)
		{
			network = [];
			container["NetworkSettings"] = network;
		}

		network["Ports"] = container["Ports"]?.DeepClone();

		bool autoRemove = (container["Config"]?["Labels"] as JsonObject)?.ContainsKey(AutoRemoveLabel) == true;
		container["HostConfig"] = new JsonObject { ["AutoRemove"] = autoRemove };

		return DockerContainerJson.ParseInspect(container.ToJsonString());
	}

	/// <summary>
	/// Reads inspected containers as entries of a list.
	/// </summary>
	/// <param name="json">The JSON array of <c>wslc inspect</c>.</param>
	/// <returns>The entries.</returns>
	public static IReadOnlyList<Models.ContainerListResponse> ParseList(string json)
		=> [.. WslcJson.Elements(json).Select(DockerContainerJson.ParseListEntry)];

	/// <summary>
	/// Reads what waiting for a container needs.
	/// </summary>
	/// <param name="json">The JSON array of <c>wslc inspect</c> for one container.</param>
	/// <returns>The status and the exit code of the container.</returns>
	public static (string? Status, long ExitCode) ParseState(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement state = document.RootElement.EnumerateArray().Single().GetProperty("State");

		return (DockerJson.String(state, "Status"), state.GetProperty("ExitCode").GetInt64());
	}
}
