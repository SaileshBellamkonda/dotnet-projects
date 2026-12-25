// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The <c>password</c> method of a client, with the password change a server can ask for.
/// </summary>
/// <remarks>
/// <para>
/// It runs only on a transport that encrypts and whose server proved a key the client accepted, and it sends a new
/// password only on one that also protects integrity. Every array it gets is overwritten with zeros once used, and no
/// password reaches a log or an exception. The prompt of a change request reaches the provider with its control
/// characters escaped. A server that keeps asking for a new password is given up on after
/// <see cref="SshClientAuthenticationOptions.MaximumPasswordChangeRounds"/> tries.
/// </para>
/// <para>
/// Specification: RFC 4252 section 8; RFC 4251 section 9.4.1.
/// </para>
/// </remarks>
public sealed class SshPasswordAuthenticationMethod : ISshClientAuthenticationMethod
{
	private readonly ISshPasswordProvider _provider;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshPasswordAuthenticationMethod"/> class.
	/// </summary>
	/// <param name="provider">What gives the passwords.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="provider"/> is <see langword="null"/>.</exception>
	public SshPasswordAuthenticationMethod(ISshPasswordProvider provider)
	{
		ArgumentNullException.ThrowIfNull(provider);
		_provider = provider;
	}

	/// <inheritdoc/>
	public string Name => "password";

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection => SshTransportProtections.Confidentiality | SshTransportProtections.ServerAuthentication;

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } =
		[new(SshMessageNumbers.AUTHENTICATION_METHOD_FIRST, SentByServer: true, MaximumCount: 1)];

	/// <inheritdoc/>
	/// <exception cref="SshAuthenticationException">
	/// Thrown when the transport protects too little, or the server asks for a new password that cannot or may not be sent.
	/// </exception>
	public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if ((context.Protection & RequiredProtection) != RequiredProtection)
		{
			throw new SshAuthenticationException("A password is sent only encrypted to a server that proved its key.");
		}

		char[]? password = await _provider.GetPasswordAsync(Ask(context, prompt: null), cancellationToken).ConfigureAwait(false);

		if (password is null)
		{
			return;
		}

		try
		{
			SshAuthenticationReply reply = await SendAsync(context, new SshPasswordFields { Password = password }, cancellationToken)
				.ConfigureAwait(false);

			for (int round = 0; reply.Status == SshAuthenticationStatus.MethodMessage; round++)
			{
				reply = await ChangeAsync(context, reply.Message, password, round, cancellationToken).ConfigureAwait(false);
			}
		}
		finally
		{
			Clear(password);
		}
	}

	private static SshPasswordRequest Ask(ISshClientAuthenticationContext context, string? prompt) =>
		new() { HostName = context.HostName, Port = context.Port, UserName = context.UserName, Prompt = prompt };

	private static void Clear(char[] secret) => CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(secret.AsSpan()));

	private static async ValueTask<SshAuthenticationReply> SendAsync(
		ISshClientAuthenticationContext context,
		SshPasswordFields fields,
		CancellationToken cancellationToken)
	{
		byte[] encoded = SshAuthenticationFields.Password(fields);

		try
		{
			await context.SendRequestAsync(encoded, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(encoded);
		}

		return await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Answers a request for a new password.</summary>
	private async ValueTask<SshAuthenticationReply> ChangeAsync(
		ISshClientAuthenticationContext context,
		SshMessage message,
		char[] password,
		int round,
		CancellationToken cancellationToken)
	{
		SshPasswordChangeRequest request = SshAuthenticationMessages.ParsePasswordChangeRequest(message);

		if ((context.Protection & SshTransportProtections.Integrity) == 0)
		{
			throw new SshAuthenticationException("The password has expired, and a new one is sent only with integrity protection.");
		}

		if (round >= context.Options.MaximumPasswordChangeRounds)
		{
			throw new SshAuthenticationException("The server keeps asking for a new password.");
		}

		char[] newPassword = await _provider
			.GetNewPasswordAsync(Ask(context, SshPeerText.ForTerminal(request.Prompt)), cancellationToken)
			.ConfigureAwait(false) ?? throw new SshAuthenticationException("The password has expired and there is no new one.");

		try
		{
			return await SendAsync(context, new SshPasswordFields { Password = password, NewPassword = newPassword }, cancellationToken)
				.ConfigureAwait(false);
		}
		finally
		{
			Clear(newPassword);
		}
	}
}
