// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// What authenticates the requests of one connection: the value of the <c>Authorization</c> header (RFC 6750, RFC 7617) or a client certificate.
/// </summary>
/// <remarks>
/// <para>Every failure has a fixed message and no inner exception, so that no part of a secret leaves with it.</para>
/// <para>The key of a client certificate stays in memory, except on Windows, where it is in a user key file until this object is disposed.</para>
/// </remarks>
internal sealed class RestConfAuthentication : IDisposable
{
	private const string MISSING = "The credentials hold no secret for the authentication mode (RestConfOptions.AuthenticationMode).";

	private const string BAD_TOKEN = "The token cannot be sent: it has to be printable ASCII without a space or a line break.";

	private const string BAD_PAIR = "The user name and password cannot be sent with basic authentication: both are needed, without a control character, and the user name without ':'.";

	private const string BAD_CERTIFICATE = "The client certificate and its key cannot be read from the PEM texts of the credentials.";

	private const string NO_KEY_FILE = "The key of the client certificate cannot be stored in a user key file, which the TLS stack of Windows needs.";

	private readonly X509Certificate2Collection _intermediates;

	private RestConfAuthentication(string? authorization, X509Certificate2? certificate, X509Certificate2Collection? intermediates)
	{
		Authorization = authorization;
		Certificate = certificate;
		_intermediates = intermediates ?? [];
	}

	/// <summary>Gets the value of the <c>Authorization</c> header, or <see langword="null"/>.</summary>
	internal string? Authorization { get; }

	/// <summary>Gets the client certificate, or <see langword="null"/>.</summary>
	internal X509Certificate2? Certificate { get; }

	/// <summary>Takes from the credentials what the mode asks for.</summary>
	/// <param name="mode">The mode.</param>
	/// <param name="credentials">The resolved credentials of the call.</param>
	/// <returns>What authenticates the connection.</returns>
	/// <exception cref="DeviceAuthenticationException">The credentials hold no secret of the mode, or one that cannot be sent.</exception>
	internal static RestConfAuthentication Create(RestConfAuthenticationMode mode, DeviceCredentials credentials)
	{
		// One PEM block may hold the certificate and the key, so each member stands in for the other.
		string? certificate = NotEmpty(credentials.ClientCertificatePem) ?? NotEmpty(credentials.ClientCertificateKeyPem);
		string? key = NotEmpty(credentials.ClientCertificateKeyPem) ?? certificate;
		string? token = NotEmpty(credentials.Token);

		if (mode == RestConfAuthenticationMode.Auto)
		{
			mode = certificate is not null ? RestConfAuthenticationMode.Certificate
				: token is not null ? RestConfAuthenticationMode.Bearer
				: RestConfAuthenticationMode.Basic;
		}

		return mode switch
		{
			RestConfAuthenticationMode.Certificate when certificate is not null => FromPem(certificate, key!),
			RestConfAuthenticationMode.Bearer when token is not null => Bearer(token),
			RestConfAuthenticationMode.Basic when NotEmpty(credentials.Password) is { } password => Basic(credentials.Username, password),
			_ => throw Failure(MISSING),
		};
	}

	/// <summary>Creates what the TLS handshake presents, or <see langword="null"/> without a certificate.</summary>
	internal SslStreamCertificateContext? CertificateContext() =>
		Certificate is null ? null : SslStreamCertificateContext.Create(Certificate, _intermediates, offline: true);

	public void Dispose()
	{
		Certificate?.Dispose();
		foreach (X509Certificate2 intermediate in _intermediates)
		{
			intermediate.Dispose();
		}
	}

	private static string? NotEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

	// RFC 6750 section 2.1. The token is not held to the characters of b64token: a device may issue others.
	private static RestConfAuthentication Bearer(string token) => token.All(static character => character is > ' ' and <= '~')
		? new($"Bearer {token}", certificate: null, intermediates: null)
		: throw Failure(BAD_TOKEN);

	// RFC 7617 section 2: no control character, and the first ':' ends the user name.
	private static RestConfAuthentication Basic(string? user, string password) =>
		NotEmpty(user) is { } name && !name.Contains(':', StringComparison.Ordinal) && !name.Any(char.IsControl) && !password.Any(char.IsControl)
			? new($"Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes($"{name}:{password}"))}", certificate: null, intermediates: null)
			: throw Failure(BAD_PAIR);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned object owns and disposes the certificates.")]
	private static RestConfAuthentication FromPem(string certificate, string key)
	{
		try
		{
			// The first certificate is the one of the client; the rest of a chain is sent with it.
			X509Certificate2 own = X509Certificate2.CreateFromPem(certificate, key);
			X509Certificate2Collection chain = [];
			chain.ImportFromPem(certificate);
			chain[0].Dispose();
			chain.RemoveAt(0);

			// Last, so that PEM texts that cannot be read leave no key file.
			return new(authorization: null, OperatingSystem.IsWindows() ? LoadIntoKeyFile(own) : own, chain);
		}
		catch (Exception ex) when (ex is CryptographicException or ArgumentException)
		{
			throw Failure(BAD_CERTIFICATE);
		}
	}

	/// <summary>Loads a certificate again through PKCS #12, which gives its key the key file that the TLS stack of Windows needs.</summary>
	/// <param name="certificate">The certificate with a key in memory, which is disposed.</param>
	/// <returns>The loaded certificate, whose key file lives as long as it does and is left behind when the process ends without disposing it.</returns>
	/// <exception cref="DeviceAuthenticationException">The key cannot be stored.</exception>
	internal static X509Certificate2 LoadIntoKeyFile(X509Certificate2 certificate)
	{
		using (certificate)
		{
			byte[] exported = [];
			try
			{
				exported = certificate.Export(X509ContentType.Pkcs12);

				// Neither persisted nor exportable: the key file goes when the certificate is disposed.
				return X509CertificateLoader.LoadPkcs12(exported, password: null, X509KeyStorageFlags.UserKeySet);
			}
			catch (CryptographicException)
			{
				throw Failure(NO_KEY_FILE);
			}
			finally
			{
				CryptographicOperations.ZeroMemory(exported);
			}
		}
	}

	private static DeviceAuthenticationException Failure(string message) => new(message) { DeviceStateImpact = DeviceStateImpact.None };
}
