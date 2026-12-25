// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

/// <summary>Adds the outbound address guard to an HTTP client.</summary>
public static class OutboundAddressGuardHttpClientBuilderExtensions
{
	/// <summary>Makes the primary handler of a client refuse blocked addresses.</summary>
	/// <param name="builder">The builder of the client.</param>
	/// <param name="options">What is permitted beyond the public addresses, and the proxy.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static IHttpClientBuilder AddOutboundAddressGuard(this IHttpClientBuilder builder, OutboundAddressGuardOptions options) =>
		throw new NotImplementedException();
}
