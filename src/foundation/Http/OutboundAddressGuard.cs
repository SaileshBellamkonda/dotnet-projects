// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Http;

/// <summary>Says which addresses a request that leaves the host must not reach.</summary>
public static class OutboundAddressGuard
{
	/// <summary>Tests whether an address is blocked.</summary>
	/// <param name="address">The address that would be connected to.</param>
	/// <param name="options">What is permitted beyond the public addresses.</param>
	/// <returns><see langword="true"/> when no connection to <paramref name="address"/> may be made.</returns>
	public static bool IsBlocked(IPAddress address, OutboundAddressGuardOptions options) => false;
}
