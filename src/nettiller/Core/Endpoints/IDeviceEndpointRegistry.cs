// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>The endpoint protocols of one credential domain, as <see cref="EndpointBuilderExtensions.AddEndpointProtocol"/> and its companions left them.</summary>
/// <remarks>
/// <para>
/// The container holds one registry for each credential domain: the unkeyed service for the default domain, and a service keyed by the name of the domain for every other one. The registry is empty in a domain that added no endpoint protocol.
/// </para>
/// </remarks>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public interface IDeviceEndpointRegistry
{
	/// <summary>Gets the descriptors of the endpoint protocols of the domain.</summary>
	/// <value>The descriptors, in the order they were added.</value>
	IReadOnlyList<DeviceEndpointDescriptor> Descriptors { get; }

	/// <summary>Finds the descriptor of an endpoint protocol.</summary>
	/// <param name="key">The key of the protocol, compared without regard to case.</param>
	/// <param name="descriptor">The descriptor, or <see langword="null"/> when the domain has none of that key.</param>
	/// <returns><see langword="true"/> when the domain has the protocol.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	bool TryGet(string key, [NotNullWhen(true)] out DeviceEndpointDescriptor? descriptor);
}
