// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>Opens a signed-in IMAP session with what a connection of type <c>imap</c> says.</summary>
/// <param name="secrets">Reads the settings that may be secret references: the server, the port, the user name and the password.</param>
/// <param name="tokens">Gets the access token of an <c>OAuth2</c> connection.</param>
internal sealed class ImapConnector(IConnectionSecrets secrets, IConnectionAccessTokenProvider tokens)
{
	/// <summary>The connection type of a mailbox.</summary>
	public const string TYPE = "imap";

	// How a setting that is read from a secret begins
	private const string SECRET_REFERENCE = "secret:";

	// How long the goodbye of a session may take
	private static readonly TimeSpan _quitTimeout = TimeSpan.FromSeconds(5);

	/// <summary>Gets how a client reaches the server.</summary>
	/// <remarks>
	/// The tests replace it, to reach a server whose certificate no client trusts. Nothing else may: it is what requires TLS.
	/// </remarks>
	internal Func<ImapClient, string, int, bool, CancellationToken, Task> Connect { get; init; } = ConnectWithTlsAsync;

	/// <summary>Connects to the server of a connection and signs in.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="logger">Sees every byte of the session.</param>
	/// <param name="secretForms">
	/// Receives every form in which the server could repeat the password or a token, and the host when it comes from a secret, also when the call fails.
	/// </param>
	/// <param name="cancellationToken">A token that cancels the connect and the sign-in.</param>
	/// <returns>A task that completes with the signed-in client, which the caller disposes.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Returned to the caller, or disposed when the call fails.")]
	public async Task<ImapClient> OpenAsync(
		ConnectionDefinition connection, IProtocolLogger logger, List<string> secretForms, CancellationToken cancellationToken)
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

		bool startTls = StartTls(connection);
		int port = await PortAsync(connection, startTls ? 143 : 993, cancellationToken).ConfigureAwait(false);

		string kind = connection.GetOptional("Auth:Kind") ?? "Basic";
		bool oauth2 = string.Equals(kind, "OAuth2", StringComparison.OrdinalIgnoreCase);
		if (!oauth2 && !string.Equals(kind, "Basic", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' signs in to a mailbox with the Auth:Kind 'Basic' or 'OAuth2' only.");
		}

		string userName = await RequireAsync(connection, "Auth:UserName", cancellationToken).ConfigureAwait(false);

		ImapClient client = new(logger);
		bool opened = false;
		try
		{
			Task ConnectAgainAsync(ImapClient reconnected, CancellationToken token) => Connect(reconnected, host, port, startTls, token);

			if (oauth2)
			{
				OAuth2SignIn signIn = new(tokens, connection, userName);
				try
				{
					// The token is got before the server is contacted
					await signIn.FetchTokenAsync(rejectedToken: null, cancellationToken).ConfigureAwait(false);
					await ConnectAgainAsync(client, cancellationToken).ConfigureAwait(false);
					await signIn.AuthenticateAsync(client, ConnectAgainAsync, cancellationToken).ConfigureAwait(false);
				}
				finally
				{
					secretForms.AddRange(signIn.Secrets);
				}
			}
			else
			{
				string password = await RequireAsync(connection, "Auth:Password", cancellationToken).ConfigureAwait(false);
				secretForms.AddRange(FormsOfPassword(userName, password));
				await ConnectAgainAsync(client, cancellationToken).ConfigureAwait(false);
				await client.AuthenticateAsync(userName, password, cancellationToken).ConfigureAwait(false);
			}

			opened = true;
			return client;
		}
		finally
		{
			if (!opened)
			{
				await client.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	/// <summary>Says goodbye. What was read stays read when this fails.</summary>
	/// <param name="client">The client of the session.</param>
	/// <returns>A task that completes when the session is closed.</returns>
	public static async Task CloseAsync(ImapClient client)
	{
		using CancellationTokenSource quit = new(_quitTimeout);
		await client.DisconnectAsync(quit: true, quit.Token).ConfigureAwait(false);
	}

	// The password as it is, as a quoted string of the LOGIN command, and in Base64 as the LOGIN and PLAIN mechanisms send it
	private static string[] FormsOfPassword(string userName, string password)
		=> password.Length == 0
			? []
			:
			[
				password,
				password.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal),
				Convert.ToBase64String(Encoding.UTF8.GetBytes(password)),
				Convert.ToBase64String(Encoding.UTF8.GetBytes($"\0{userName}\0{password}")),
			];

	// The value of 'Tls' says where TLS starts; there is no value without TLS
	private static bool StartTls(ConnectionDefinition connection)
	{
		string mode = connection.GetOptional("Tls") ?? "Implicit";
		if (string.Equals(mode, "Implicit", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		return string.Equals(mode, "StartTls", StringComparison.OrdinalIgnoreCase)
			? true
			: throw new InvalidOperationException($"The setting 'Tls' of the connection '{connection.Name}' is 'Implicit' or 'StartTls'.");
	}

	// Never Auto and never StartTlsWhenAvailable: a server that offers no TLS gets no sign-in
	private static async Task ConnectWithTlsAsync(ImapClient client, string host, int port, bool startTls, CancellationToken cancellationToken)
	{
		await client.ConnectAsync(host, port, startTls ? SecureSocketOptions.StartTls : SecureSocketOptions.SslOnConnect, cancellationToken)
			.ConfigureAwait(false);
		if (!client.IsSecure)
		{
			throw new InvalidOperationException("The connection to the server is not encrypted, so nothing was sent to sign in.");
		}
	}

	// The message quotes no value, which can come from a secret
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

	private async Task<string> RequireAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
		=> await secrets.ReadAsync(connection, key, cancellationToken).ConfigureAwait(false)
			?? throw new InvalidOperationException($"The connection '{connection.Name}' has no setting '{key}'.");
}
