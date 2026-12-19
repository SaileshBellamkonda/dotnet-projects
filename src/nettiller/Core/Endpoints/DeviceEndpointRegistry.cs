// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // The endpoint model is experimental; NetTiller.Core implements it.

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>The registry of one credential domain, built from the registrations that the container holds for the domain.</summary>
internal sealed class DeviceEndpointRegistry : IDeviceEndpointRegistry
{
	private readonly Dictionary<string, DeviceEndpointDescriptor> _byKey;

	/// <summary>Initializes a new instance of the <see cref="DeviceEndpointRegistry"/> class.</summary>
	/// <param name="registrations">The registrations of the domain, in the order they were added.</param>
	internal DeviceEndpointRegistry(IEnumerable<Registration> registrations)
	{
		ArgumentNullException.ThrowIfNull(registrations);

		DeviceEndpointDescriptor[] descriptors = [.. registrations.Select(static registration => registration.Descriptor)];
		Descriptors = Array.AsReadOnly(descriptors);
		_byKey = descriptors.ToDictionary(static descriptor => descriptor.Key, StringComparer.OrdinalIgnoreCase);
	}

	/// <inheritdoc/>
	public IReadOnlyList<DeviceEndpointDescriptor> Descriptors { get; }

	/// <inheritdoc/>
	public bool TryGet(string key, [NotNullWhen(true)] out DeviceEndpointDescriptor? descriptor)
	{
		ArgumentNullException.ThrowIfNull(key);

		return _byKey.TryGetValue(key, out descriptor);
	}

	/// <summary>One endpoint protocol of one credential domain, as the container holds it: keyed by the name of the domain, unkeyed for the default one.</summary>
	/// <param name="Descriptor">The descriptor of the protocol.</param>
	internal sealed record Registration(DeviceEndpointDescriptor Descriptor);
}
