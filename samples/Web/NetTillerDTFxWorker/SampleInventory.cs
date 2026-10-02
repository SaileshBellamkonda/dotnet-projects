// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Web.NetTillerDTFxWorker;

/// <summary>
/// The static device inventory: names, hosts, device types, service keys (credential domains) and tags. It carries no credentials.
/// </summary>
/// <param name="Devices">The devices, in the shape the orchestrations take them.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by System.Text.Json when deserializing the inventory file.")]
internal sealed record SampleInventory(IReadOnlyList<DeviceTargetV2> Devices)
{
	private static readonly JsonSerializerOptions _json = new() { PropertyNameCaseInsensitive = true };

	/// <summary>Reads an inventory file.</summary>
	/// <param name="path">The file path, absolute or relative to the current directory or the application folder.</param>
	/// <returns>The inventory.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the file holds no devices.</exception>
	public static SampleInventory Load(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		// A relative path is looked up in the current directory first (your own inventory), then next to the application (the bundled one).
		string fullPath = Path.GetFullPath(path);
		if (!File.Exists(fullPath))
		{
			fullPath = Path.Combine(AppContext.BaseDirectory, path);
		}

		SampleInventory? inventory = JsonSerializer.Deserialize<SampleInventory>(File.ReadAllText(fullPath), _json);
		return inventory is { Devices.Count: > 0 } ? inventory : throw new InvalidOperationException($"The inventory '{path}' lists no devices.");
	}

	/// <summary>Finds a device by name.</summary>
	/// <param name="name">The device name, or <see langword="null"/> for the first device.</param>
	/// <returns>The device.</returns>
	/// <exception cref="InvalidOperationException">Thrown when no device has that name.</exception>
	public DeviceTargetV2 Find(string? name) =>
		string.IsNullOrWhiteSpace(name)
			? Devices[0]
			: Devices.FirstOrDefault(device => string.Equals(device.Name, name, StringComparison.OrdinalIgnoreCase))
				?? throw new InvalidOperationException($"The inventory has no device named '{name}'.");
}
