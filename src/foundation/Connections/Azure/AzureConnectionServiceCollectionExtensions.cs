// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections.Azure.Internal;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections.Azure;

/// <summary>Registers the Azure authentication kind of connections.</summary>
public static class AzureConnectionServiceCollectionExtensions
{
	/// <summary>Adds the authentication kind <c>Azure</c>, which sends a Microsoft Entra ID token.</summary>
	/// <param name="services">The services to add to.</param>
	/// <returns><paramref name="services"/> for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A connection uses it with <c>Auth:Kind</c> <c>Azure</c>. The package README lists the settings. <c>AddConnections</c> has to be called too.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddAzureConnectionAuthentication(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		return services.AddConnectionAuthenticator<AzureConnectionAuthenticator>();
	}
}
