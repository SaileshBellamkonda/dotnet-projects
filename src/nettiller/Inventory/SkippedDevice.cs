// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// A device that a source read but did not list, so that it does not disappear without a word.
/// </summary>
public sealed record SkippedDevice
{
	private readonly FrozenDictionary<string, string> _attributes = FrozenDictionary<string, string>.Empty;

	/// <summary>Gets the name of the source that skipped the device.</summary>
	/// <value>An <see cref="IDeviceInventorySource.Name"/>.</value>
	public required string Source { get; init; }

	/// <summary>Gets the key of the device.</summary>
	/// <value>The <see cref="DeviceInventoryEntry.DeviceKey"/> the device would have, or <see langword="null"/> when the source could not tell.</value>
	public string? DeviceKey { get; init; }

	/// <summary>Gets the name of the device.</summary>
	/// <value>The name when the device has one that is valid text, otherwise <see langword="null"/>.</value>
	public string? Name { get; init; }

	/// <summary>Gets why the device was skipped.</summary>
	/// <value>One of the reasons of <see cref="SkippedDeviceReason"/>.</value>
	public required SkippedDeviceReason Reason { get; init; }

	/// <summary>Gets what is known about the hardware of the device.</summary>
	/// <value>Attributes named by <see cref="DeviceInventoryAttributes"/>, such as the manufacturer and the model; a read-only map, empty by default. Assigning a map copies it.</value>
	/// <exception cref="ArgumentNullException">A <see langword="null"/> map is assigned.</exception>
	public IReadOnlyDictionary<string, string> Attributes
	{
		get => _attributes;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			_attributes = value.ToFrozenDictionary(StringComparer.Ordinal);
		}
	}
}
