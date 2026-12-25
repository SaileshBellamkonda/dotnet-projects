// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.NetTiller.Inventory.Nautobot;

// What the source reads of the answers of Nautobot at depth 1. A member that is not declared here is passed over, so a newer server can add members without breaking a listing.

internal sealed record NautobotDevice
{
	public string? Id { get; init; }

	public string? Name { get; init; }

	public NautobotNamed? Status { get; init; }

	public NautobotDeviceType? DeviceType { get; init; }

	public NautobotNamed? Role { get; init; }

	public NautobotPlatform? Platform { get; init; }

	public NautobotNamed? Location { get; init; }

	[JsonPropertyName("primary_ip4")]
	public NautobotAddress? PrimaryIPv4 { get; init; }

	[JsonPropertyName("primary_ip6")]
	public NautobotAddress? PrimaryIPv6 { get; init; }

	public string? Serial { get; init; }

	public IReadOnlyList<NautobotNamed?>? Tags { get; init; }

	// The values stay as sent, because their shape differs between field types.
	public IReadOnlyDictionary<string, JsonElement>? CustomFields { get; init; }
}

internal sealed record NautobotNamed
{
	public string? Name { get; init; }
}

internal sealed record NautobotPlatform
{
	public string? Name { get; init; }

	public string? NetworkDriver { get; init; }

	// From the name of a library to its driver. The values stay as sent, so that an odd one does not lose the device.
	public IReadOnlyDictionary<string, JsonElement>? NetworkDriverMappings { get; init; }
}

internal sealed record NautobotDeviceType
{
	public string? Id { get; init; }

	// A device of depth 1 names its manufacturer by id only; the device type listing of depth 1 has the name.
	public NautobotNamed? Manufacturer { get; init; }

	public string? Model { get; init; }

	public string? PartNumber { get; init; }
}

internal sealed record NautobotAddress
{
	public string? Address { get; init; }
}

internal sealed record NautobotHardwareNotice
{
	// At depth 0 the reference has the id only, so the model comes from the device type listing.
	public NautobotDeviceType? DeviceType { get; init; }

	// Set instead of a device type on the notice of a part.
	public string? InventoryItem { get; init; }

	// The dates stay as text, so that only the one form of them is taken.
	public string? EndOfSale { get; init; }

	public string? EndOfSupport { get; init; }

	public string? EndOfSwReleases { get; init; }

	public string? EndOfSecurityPatches { get; init; }

	public string? DocumentationUrl { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(NautobotDevice))]
[JsonSerializable(typeof(NautobotDeviceType))]
[JsonSerializable(typeof(NautobotHardwareNotice))]
internal sealed partial class NautobotJsonContext : JsonSerializerContext;
