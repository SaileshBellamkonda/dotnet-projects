// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

/// <summary>A request was not sent because its target address is blocked.</summary>
/// <remarks>The message is fixed and holds no address, since an address can be a secret or tell a caller what the internal network holds.</remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A free message could carry the address.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "A free message could carry the address.")]
public sealed class OutboundAddressBlockedException : HttpRequestException
{
	/// <summary>Initializes a new instance of the <see cref="OutboundAddressBlockedException"/> class.</summary>
	public OutboundAddressBlockedException()
		: base("The request was not sent: its target address is blocked.")
	{
	}
}
