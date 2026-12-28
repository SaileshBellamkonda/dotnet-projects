// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using MailKit;
using MailKit.Security;

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>Signs one send or mailbox step in with <c>XOAUTH2</c> and the access token of a connection.</summary>
/// <param name="tokens">Gets the access token.</param>
/// <param name="connection">The connection, which the step has been allowed to use.</param>
/// <param name="userName">The account that signs in.</param>
internal sealed class OAuth2SignIn(IConnectionAccessTokenProvider tokens, ConnectionDefinition connection, string userName)
{
	private readonly List<string> _secrets = [];
	private string _token = string.Empty;

	/// <summary>Gets every form in which a server could repeat a token of this sign-in, to take them out of a failure.</summary>
	public IReadOnlyList<string> Secrets => _secrets;

	/// <summary>Gets a token, before the server is contacted.</summary>
	/// <param name="rejectedToken">The token the server refused, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A token that cancels the request.</param>
	/// <returns>A task that completes with the token at hand.</returns>
	public async Task FetchTokenAsync(string? rejectedToken, CancellationToken cancellationToken)
	{
		ConnectionAccessToken token = await tokens.GetAsync(connection, rejectedToken, cancellationToken).ConfigureAwait(false);
		_token = token.Value;
		_secrets.Add(_token);
		_secrets.Add(Convert.ToBase64String(Encoding.UTF8.GetBytes(_token)));
		_secrets.Add(Convert.ToBase64String(Encoding.UTF8.GetBytes($"user={userName}\u0001auth=Bearer {_token}\u0001\u0001")));
	}

	/// <summary>Signs a connected client in, and once more with a new token when the server refuses the first.</summary>
	/// <param name="client">The connected client.</param>
	/// <param name="connect">Connects the client again for the second token.</param>
	/// <typeparam name="TClient">The kind of mail client: SMTP and IMAP sign in the same way.</typeparam>
	/// <param name="cancellationToken">A token that cancels the sign-in.</param>
	/// <returns>A task that completes when the client is signed in.</returns>
	/// <exception cref="AuthenticationException">The server refused the second token.</exception>
	public async Task AuthenticateAsync<TClient>(TClient client, Func<TClient, CancellationToken, Task> connect, CancellationToken cancellationToken)
		where TClient : IMailService
	{
		try
		{
			await client.AuthenticateAsync(new SaslMechanismOAuth2(userName, _token), cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is AuthenticationException or SaslException)
		{
			await FetchTokenAsync(_token, cancellationToken).ConfigureAwait(false);

			// A server may close the connection with its refusal, which the client only notices when it next reads
			await client.DisconnectAsync(quit: false, cancellationToken).ConfigureAwait(false);
			await connect(client, cancellationToken).ConfigureAwait(false);
			await client.AuthenticateAsync(new SaslMechanismOAuth2(userName, _token), cancellationToken).ConfigureAwait(false);
		}
	}
}
