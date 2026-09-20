// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The secrets of a connection, as the recorder and the replay both take them: one list that the two share, so that what a recording masks is what a replay masks.
/// </summary>
internal static class ConnectionSecrets
{
	/// <summary>Lists the secrets of a connection: those of the request, of the options of the credential domain and of the secrets contributors of the domain.</summary>
	/// <param name="request">The request of the connection.</param>
	/// <param name="options">The options of the credential domain.</param>
	/// <param name="services">The container, which holds the secrets contributors.</param>
	/// <param name="domain">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The secrets; one that is not set is <see langword="null"/>.</returns>
	internal static IEnumerable<string?> Of(DeviceTransportRequest request, NetTillerOptions options, IServiceProvider services, string? domain)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(services);

		IEnumerable<ISecretsContributor> contributors = domain is null ? services.GetServices<ISecretsContributor>() : services.GetKeyedServices<ISecretsContributor>(domain);
		return
		[
			request.Password,
			request.PrivateKey,
			request.PrivateKeyPassphrase,
			options.Password,
			options.PrivilegedModeSecret,
			options.PrivateKey,
			options.PrivateKeyPassphrase,
			.. contributors.SelectMany(static contributor => contributor.GetSecrets()),
		];
	}
}
