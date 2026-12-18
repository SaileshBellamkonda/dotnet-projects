// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Turns the credentials of an endpoint into the values to sign in with. An endpoint does not use the connection options of the command line, so every secret member is decoded here.
/// </summary>
internal static class EndpointCredentials
{
	/// <summary>Decodes every secret reference of the credentials. The user name is trimmed and never decoded.</summary>
	/// <param name="credentials">The credentials as the provider returned them.</param>
	/// <param name="decoders">The secret decoders of the credential domain.</param>
	/// <param name="cancellationToken">A token to cancel the decoding.</param>
	/// <returns>A copy that holds values instead of references.</returns>
	/// <exception cref="DeviceAuthenticationException">A reference cannot be decoded, or its value breaks a rule of the member.</exception>
	internal static async ValueTask<DeviceCredentials> ResolveAsync(DeviceCredentials credentials, SecretDecoders decoders, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(credentials);
		ArgumentNullException.ThrowIfNull(decoders);

		string? password = await decoders.ResolveAsync(credentials.Password, SecretMember.Password, cancellationToken).ConfigureAwait(false);
		string? privilegedModeSecret = await decoders.ResolveAsync(credentials.PrivilegedModeSecret, SecretMember.PrivilegedModeSecret, cancellationToken).ConfigureAwait(false);
		string? privateKey = await decoders.ResolveAsync(credentials.PrivateKey, SecretMember.PrivateKey, cancellationToken).ConfigureAwait(false);
		string? privateKeyPassphrase = await decoders.ResolveAsync(credentials.PrivateKeyPassphrase, SecretMember.PrivateKeyPassphrase, cancellationToken).ConfigureAwait(false);
#pragma warning disable GBNP0003 // the experimental members of the endpoint credentials
		string? token = await decoders.ResolveAsync(credentials.Token, SecretMember.Token, cancellationToken).ConfigureAwait(false);
		string? certificate = await decoders.ResolveAsync(credentials.ClientCertificatePem, SecretMember.ClientCertificatePem, cancellationToken).ConfigureAwait(false);
		string? certificateKey = await decoders.ResolveAsync(credentials.ClientCertificateKeyPem, SecretMember.ClientCertificateKeyPem, cancellationToken).ConfigureAwait(false);

		Dictionary<string, string>? additional = null;
		if (credentials.Additional is { } entries)
		{
			additional = new Dictionary<string, string>(entries.Count, StringComparer.Ordinal);
			foreach (KeyValuePair<string, string> entry in entries)
			{
				// A reference is not null, and what a decoder returns is not null either.
				additional[entry.Key] = (await decoders.ResolveAsync(entry.Value, SecretMember.Additional, cancellationToken).ConfigureAwait(false))!;
			}
		}

		return credentials with
		{
			Username = credentials.Username?.Trim(),
			Password = password,
			PrivilegedModeSecret = privilegedModeSecret,
			PrivateKey = privateKey,
			PrivateKeyPassphrase = privateKeyPassphrase,
			Token = token,
			ClientCertificatePem = certificate,
			ClientCertificateKeyPem = certificateKey,
			Additional = additional,
		};
#pragma warning restore GBNP0003
	}
}
