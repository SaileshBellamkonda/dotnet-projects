// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Ldap.Internal;

/// <summary>Reads and checks the settings of a connection of type <c>ldap</c>.</summary>
/// <remarks>No message quotes a value, which can come from a secret.</remarks>
internal sealed partial class LdapSettingsReader(IConnectionSecrets secrets)
{
	public const string TYPE = "ldap";

	public async Task<LdapSettings> ReadAsync(ConnectionDefinition connection, LdapStepOptions options, CancellationToken cancellationToken)
	{
		if (!string.Equals(connection.Type, TYPE, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' is not of the type '{TYPE}'.");
		}

		string host = await RequireAsync(connection, "Host", cancellationToken).ConfigureAwait(false);
		if (!HostName().IsMatch(host))
		{
			throw new InvalidOperationException($"The setting 'Host' of the connection '{connection.Name}' is not a host name or an address.");
		}

		LdapTlsMode tls = connection.GetOptional("Tls")?.ToUpperInvariant() switch
		{
			null or "LDAPS" => LdapTlsMode.Ldaps,
			"STARTTLS" => LdapTlsMode.StartTls,
			"NONE" when options.AllowPlaintext => LdapTlsMode.None,
			"NONE" => throw new InvalidOperationException($"The connection '{connection.Name}' has no TLS, which needs AllowPlaintext."),
			_ => throw new InvalidOperationException($"The setting 'Tls' of the connection '{connection.Name}' is not Ldaps, StartTls or None."),
		};
		int port = connection.GetInt32("Port", tls == LdapTlsMode.Ldaps ? 636 : 389);
		if (port is < 1 or > 65535)
		{
			throw new InvalidOperationException($"The setting 'Port' of the connection '{connection.Name}' is not a port number.");
		}

		string? certificates = string.IsNullOrEmpty(options.TrustedCertificateDirectory) ? null : options.TrustedCertificateDirectory;
		if (certificates is not null && !Directory.Exists(certificates))
		{
			throw new InvalidOperationException("The TrustedCertificateDirectory does not exist.");
		}

		// A bind with an empty password is an anonymous one that reports success, so both must be there
		return new LdapSettings
		{
			Host = host,
			Port = port,
			Tls = tls,
			UserName = await RequireAsync(connection, "Auth:UserName", cancellationToken).ConfigureAwait(false),
			Password = await RequireAsync(connection, "Auth:Password", cancellationToken).ConfigureAwait(false),
			CertificateDirectory = certificates,
			Timeout = options.Timeout,
		};
	}

	private async Task<string> RequireAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
	{
		string? value = await secrets.ReadAsync(connection, key, cancellationToken).ConfigureAwait(false);
		return string.IsNullOrEmpty(value)
			? throw new InvalidOperationException($"The connection '{connection.Name}' has no setting '{key}'.")
			: value;
	}

	[GeneratedRegex(@"^[A-Za-z0-9\[_:][A-Za-z0-9\[\]_.:-]*\z", RegexOptions.CultureInvariant)]
	private static partial Regex HostName();
}
