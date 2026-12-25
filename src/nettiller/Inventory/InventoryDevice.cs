// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// One device as an inventory server describes it, before it is an entry. A source fills it from its own shape of answer and <see cref="InventoryDeviceMapper"/> decides what becomes of it.
/// </summary>
/// <remarks>The texts are as the server sent them; the mapper checks them.</remarks>
public sealed record InventoryDevice
{
	/// <summary>Gets the id of the device on its server.</summary>
	/// <value>The id, or <see langword="null"/> when none can be told. Devices of one id are one device. A blank id, and one that <see cref="InventoryFieldRules.IsValidText"/> refuses, counts as none.</value>
	public string? Id { get; init; }

	/// <summary>Gets the name of the device.</summary>
	/// <value>The name, or <see langword="null"/> when the device has none.</value>
	public string? Name { get; init; }

	/// <summary>Gets whether the source could not read what decides about the device.</summary>
	/// <value><see langword="true"/> when the device is to be skipped as unreadable.</value>
	public bool IsUnreadable { get; init; }

	/// <summary>Gets the status that the status filter is compared with.</summary>
	/// <value>The status, or <see langword="null"/> when the device has none.</value>
	public string? Status { get; init; }

	/// <summary>Gets the manufacturer of the hardware.</summary>
	/// <value>A name, or <see langword="null"/>.</value>
	public string? Manufacturer { get; init; }

	/// <summary>Gets the model of the hardware.</summary>
	/// <value>A name, or <see langword="null"/>.</value>
	public string? Model { get; init; }

	/// <summary>Gets the part number of the hardware.</summary>
	/// <value>A part number, or <see langword="null"/>.</value>
	public string? PartNumber { get; init; }

	/// <summary>Gets the serial number of the device.</summary>
	/// <value>A serial number, or <see langword="null"/>.</value>
	public string? SerialNumber { get; init; }

	/// <summary>Gets the platform of the device, which <see cref="InventoryDeviceOptions.PlatformMap"/> is looked up by.</summary>
	/// <value>A name, or <see langword="null"/>.</value>
	public string? Platform { get; init; }

	/// <summary>Gets the device type that the server itself gives the platform, for one that the map does not list.</summary>
	/// <value>A device type, or <see langword="null"/>.</value>
	public string? DefaultDeviceType { get; init; }

	/// <summary>Gets the role of the device.</summary>
	/// <value>A name, or <see langword="null"/>.</value>
	public string? Role { get; init; }

	/// <summary>Gets the place of the device, such as its site or location.</summary>
	/// <value>A name, or <see langword="null"/>.</value>
	public string? Site { get; init; }

	/// <summary>Gets the tags of the device.</summary>
	/// <value>Tag names; empty ones are passed over.</value>
	public IReadOnlyList<string?> Tags { get; init; } = [];

	/// <summary>Gets the primary IPv4 address.</summary>
	/// <value>An address with or without a prefix length, or <see langword="null"/>.</value>
	public string? PrimaryIPv4 { get; init; }

	/// <summary>Gets the primary IPv6 address.</summary>
	/// <value>An address with or without a prefix length, or <see langword="null"/>.</value>
	public string? PrimaryIPv6 { get; init; }

	/// <summary>Gets the custom fields of the device.</summary>
	/// <value>The members as the server sent them, by field name; empty by default.</value>
	public IReadOnlyDictionary<string, JsonElement> CustomFields { get; init; } = FrozenDictionary<string, JsonElement>.Empty;

	/// <summary>Reads one item of a device collection, so that one that cannot be read is one unreadable device and fails nothing else.</summary>
	/// <typeparam name="TItem">What the source reads of an item.</typeparam>
	/// <param name="item">The item as the server sent it.</param>
	/// <param name="itemType">How it is read.</param>
	/// <param name="id">The id of the item, for a device that cannot be read; <see langword="null"/> when none can be told.</param>
	/// <param name="convert">Gives the device of what was read, or <see langword="null"/> when that is not enough to be one.</param>
	/// <returns>The device. An unreadable one has <paramref name="id"/> and the <c>name</c> member of the item when that is a text.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="itemType"/> or <paramref name="convert"/> is <see langword="null"/>.</exception>
	public static InventoryDevice Read<TItem>(JsonElement item, JsonTypeInfo<TItem> itemType, string? id, Func<TItem, InventoryDevice?> convert)
		where TItem : class
	{
		ArgumentNullException.ThrowIfNull(itemType);
		ArgumentNullException.ThrowIfNull(convert);

		TItem? read = null;
		try
		{
			read = item.Deserialize(itemType);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// The device is unreadable.
		}

		return (read is null ? null : convert(read)) ?? new InventoryDevice { Id = id, Name = NameOf(item), IsUnreadable = true };
	}

	private static string? NameOf(JsonElement item)
	{
		try
		{
			return item.ValueKind == JsonValueKind.Object && item.TryGetProperty("name", out JsonElement name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
		}
		catch (InvalidOperationException)
		{
			return null;
		}
	}
}
