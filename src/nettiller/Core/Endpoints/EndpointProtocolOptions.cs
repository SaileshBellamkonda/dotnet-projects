// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// The settings of an endpoint protocol that a host may change with <see cref="EndpointBuilderExtensions.UpdateEndpointProtocol"/>. The change starts from the values of the protocol; the other members of its
/// <see cref="DeviceEndpointDescriptor"/> belong to the package that added it.
/// </summary>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class EndpointProtocolOptions
{
	/// <summary>Gets or sets the number of slots of the protocol's own pool, see <see cref="DeviceEndpointDescriptor.DefaultCapacity"/>.</summary>
	/// <value>A positive number.</value>
	public int DefaultCapacity { get; set; } = 1;

	/// <summary>Gets or sets the pool whose slots the endpoints of the protocol take, see <see cref="DeviceEndpointDescriptor.LeaseGroup"/>.</summary>
	/// <value>A name with the grammar of a protocol key, or <see langword="null"/> for a pool of the protocol's own.</value>
	public string? LeaseGroup { get; set; }

	/// <summary>Gets or sets whether every operation is one guarded attempt, see <see cref="DeviceEndpointDescriptor.GuardEveryOperation"/>.</summary>
	/// <value><see langword="true"/> for a protocol that holds no session.</value>
	public bool GuardEveryOperation { get; set; }
}
