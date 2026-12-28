// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>Opens a signed-in FTP session with what a connection of type <c>ftp</c> says.</summary>
/// <param name="secrets">Reads the settings that may be secret references: the server, the port, the user name and the password.</param>
internal sealed class FtpConnector(IConnectionSecrets secrets)
{
	/// <summary>The connection type of an FTP server.</summary>
	public const string TYPE = "ftp";

	// How a setting that is read from a secret begins
	private const string SECRET_REFERENCE = "secret:";

	/// <summary>Gets how a client reaches the server and signs in.</summary>
	/// <remarks>The tests replace it, to stand in for a server. Nothing else may: it is what checks the certificate.</remarks>
	internal Func<FtpConnectionSettings, CancellationToken, Task<IFtpConnection>> Connect { get; init; } = FluentFtpConnection.OpenAsync;

	/// <summary>Reads the settings of a connection, connects to its server and signs in.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether a connection may say that it uses no TLS.</param>
	/// <param name="secretForms">
	/// Receives every form in which the server could repeat the password, and the host when it comes from a secret, also when the call fails.
	/// </param>
	/// <param name="cancellationToken">A token that cancels the connect and the sign-in.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the signed-in session, which the caller disposes.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	public async Task<IFtpConnection> OpenAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		FtpConnectionSettings settings = await ReadAsync(connection, allowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
		return await Connect(settings, cancellationToken).ConfigureAwait(false);
	}

	// No message quotes a value, which can come from a secret
	private async Task<FtpConnectionSettings> ReadAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		if (!string.Equals(connection.Type, TYPE, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' is not of the type '{TYPE}'.");
		}

		string host = await RequireAsync(connection, "Host", cancellationToken).ConfigureAwait(false);
		if (connection.GetRequired("Host").StartsWith(SECRET_REFERENCE, StringComparison.Ordinal))
		{
			secretForms.Add(host);
		}

		FtpTlsMode tls = TlsMode(connection);
		if (tls == FtpTlsMode.None && !allowPlaintext)
		{
			throw new InvalidOperationException(
				$"The connection '{connection.Name}' asks for FTP without TLS, which FtpStepOptions.AllowPlaintext has to allow.");
		}

		if (connection.GetOptional("Auth:Kind") is { } kind && !string.Equals(kind, "Basic", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' signs in to an FTP server with the Auth:Kind 'Basic' only.");
		}

		string userName = await RequireAsync(connection, "Auth:UserName", cancellationToken).ConfigureAwait(false);
		string password = await RequireAsync(connection, "Auth:Password", cancellationToken).ConfigureAwait(false);

		// The password as it is, and without the spaces that a server drops when it quotes the command
		secretForms.AddRange(((string[])[password, password.Trim()]).Where(static form => !string.IsNullOrWhiteSpace(form)).Distinct(StringComparer.Ordinal));

		// A line break in a value would end its command and start another
		if (((string[])[host, userName, password]).Any(static value => value.Any(char.IsControl)))
		{
			throw new InvalidOperationException($"The host, the user name or the password of the connection '{connection.Name}' holds a control character.");
		}

		return new FtpConnectionSettings
		{
			Host = host,
			Port = await PortAsync(connection, tls == FtpTlsMode.Implicit ? 990 : 21, cancellationToken).ConfigureAwait(false),
			UserName = userName,
			Password = password,
			Tls = tls,
			CertificateThumbprint = await ThumbprintAsync(connection, cancellationToken).ConfigureAwait(false),
		};
	}

	private static FtpTlsMode TlsMode(ConnectionDefinition connection)
	{
		string mode = connection.GetOptional("Tls") ?? nameof(FtpTlsMode.Explicit);
		foreach (FtpTlsMode known in Enum.GetValues<FtpTlsMode>())
		{
			if (string.Equals(mode, known.ToString(), StringComparison.OrdinalIgnoreCase))
			{
				return known;
			}
		}

		throw new InvalidOperationException($"The setting 'Tls' of the connection '{connection.Name}' is 'Explicit', 'Implicit' or 'None'.");
	}

	private async Task<int> PortAsync(ConnectionDefinition connection, int fallback, CancellationToken cancellationToken)
	{
		string? setting = await secrets.ReadAsync(connection, "Port", cancellationToken).ConfigureAwait(false);
		if (setting is null)
		{
			return fallback;
		}

		return int.TryParse(setting, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port) && port is >= 1 and <= 65535
			? port
			: throw new InvalidOperationException($"The setting 'Port' of the connection '{connection.Name}' is not a port number.");
	}

	private async Task<string?> ThumbprintAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		string? setting = await secrets.ReadAsync(connection, "CertificateThumbprint", cancellationToken).ConfigureAwait(false);
		if (setting is null)
		{
			return null;
		}

		return FtpCertificatePolicy.Normalize(setting)
			?? throw new InvalidOperationException(
				$"The setting 'CertificateThumbprint' of the connection '{connection.Name}' is not a SHA-256 thumbprint of 64 hexadecimal characters.");
	}

	private async Task<string> RequireAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
		=> await secrets.ReadAsync(connection, key, cancellationToken).ConfigureAwait(false)
			?? throw new InvalidOperationException($"The connection '{connection.Name}' has no setting '{key}'.");
}
