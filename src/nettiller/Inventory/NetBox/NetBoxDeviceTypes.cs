// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The device type collection, which both sources read: it holds what the device listing and the lifecycle records leave out.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class NetBoxDeviceTypes
{
	internal const string PATH = "api/dcim/device-types/";

	internal const string FIELDS = "fields=id,manufacturer,model,part_number";

	// A device type that cannot be read is not there for what refers to it.
	internal static Dictionary<long, NetBoxDeviceType> ById(IReadOnlyList<JsonElement> items)
	{
		Dictionary<long, NetBoxDeviceType> types = [];
		foreach (JsonElement item in items)
		{
			try
			{
				if (item.Deserialize(NetBoxJsonContext.Default.NetBoxDeviceType) is { Id: > 0 } type)
				{
					types[type.Id] = type;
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
