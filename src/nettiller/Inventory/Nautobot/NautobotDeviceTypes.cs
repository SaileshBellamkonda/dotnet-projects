// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// The device type collection, which both sources read: it holds what the device listing and the lifecycle records leave out.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class NautobotDeviceTypes
{
	internal const string PATH = "api/dcim/device-types/";

	// Without the depth the manufacturer is an id only. The order of the ids keeps a device type on its page while the pages are read.
	internal const string QUERY = "depth=1&sort=id";

	// A device type that cannot be read or has no id is not there for what refers to it.
	internal static Dictionary<string, NautobotDeviceType> ById(IReadOnlyList<JsonElement> items)
	{
		Dictionary<string, NautobotDeviceType> types = new(StringComparer.Ordinal);
		foreach (JsonElement item in items)
		{
			try
			{
				if (item.Deserialize(NautobotJsonContext.Default.NautobotDeviceType) is { Id: { Length: > 0 } id } type)
				{
					types[id] = type;
				}
			}
			catch (Exception exception) when (exception is JsonException or InvalidOperationException)
			{
				// Left out.
			}
		}

		return types;
	}
}
