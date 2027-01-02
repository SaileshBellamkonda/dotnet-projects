// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections.Aws.Internal;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections.Aws;

/// <summary>Registers the AWS authentication kind of connections.</summary>
public static class AwsConnectionServiceCollectionExtensions
{
	/// <summary>Adds the authentication kind <c>AwsSigV4</c>, which signs every attempt with AWS Signature Version 4.</summary>
	/// <param name="services">The services to add to.</param>
	/// <returns><paramref name="services"/> for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A connection uses it with <c>Auth:Kind</c> <c>AwsSigV4</c>. The package README lists the settings. <c>AddConnections</c> has to be called too.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddAwsConnectionAuthentication(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		return services.AddConnectionAuthenticator<AwsSigV4ConnectionAuthenticator>();
	}
}
