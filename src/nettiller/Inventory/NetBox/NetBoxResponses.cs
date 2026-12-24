// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.NetTiller.Inventory.NetBox;

// What the source reads of the answers of NetBox. A member that is not declared here is passed over, so a newer server can add members without breaking a listing.

internal sealed record NetBoxDevice
{
	public long Id { get; init; }

	public string? Name { get; init; }

	public NetBoxStatus? Status { get; init; }

	public NetBoxDeviceType? DeviceType { get; init; }

	public NetBoxNamed? Role { get; init; }

	public NetBoxNamed? Platform { get; init; }

	public NetBoxNamed? Site { get; init; }

	[JsonPropertyName("primary_ip4")]
	public NetBoxAddress? PrimaryIPv4 { get; init; }

	[JsonPropertyName("primary_ip6")]
	public NetBoxAddress? PrimaryIPv6 { get; init; }

	public string? Serial { get; init; }

	public IReadOnlyList<NetBoxNamed?>? Tags { get; init; }

	// The values stay as sent, because their shape differs between field types and between releases.
	public IReadOnlyDictionary<string, JsonElement>? CustomFields { get; init; }
}

internal sealed record NetBoxStatus
{
	public string? Value { get; init; }
}

internal sealed record NetBoxNamed
{
	public string? Name { get; init; }
}

internal sealed record NetBoxDeviceType
{
	public long Id { get; init; }

	public NetBoxNamed? Manufacturer { get; init; }

	public string? Model { get; init; }

	// Only the device type listing has it.
	public string? PartNumber { get; init; }
}

internal sealed record NetBoxAddress
{
	public string? Address { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(NetBoxDevice))]
[JsonSerializable(typeof(NetBoxDeviceType))]
internal sealed partial class NetBoxJsonContext : JsonSerializerContext;
