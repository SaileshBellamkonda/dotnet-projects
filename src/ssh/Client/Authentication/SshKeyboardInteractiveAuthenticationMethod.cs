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
/// The <c>keyboard-interactive</c> method of a client, whose questions a prompt handler answers.
/// </summary>
/// <remarks>
/// <para>
/// The answers are often passwords, so the method runs only on a transport that encrypts and whose server proved a
/// key the client accepted.
/// </para>
/// <para>
/// Names, instructions and questions of the server reach the handler with their control characters escaped. A round
/// without questions reaches it too and is answered with no responses. An empty question, more questions than
/// <see cref="SshClientAuthenticationOptions.MaximumPrompts"/> or a message that does not belong here ends the
/// connection, and after <see cref="SshClientAuthenticationOptions.MaximumPromptRounds"/> rounds the method gives up.
/// Every answer is overwritten with zeros once used and none reaches a log or an exception.
/// </para>
/// <para>
/// Specification: RFC 4256 sections 3.1 to 3.4.
/// </para>
/// </remarks>
public sealed class SshKeyboardInteractiveAuthenticationMethod : ISshClientAuthenticationMethod
{
	private const byte INFORMATION_REQUEST = 60;
	private const byte INFORMATION_RESPONSE = 61;

	private readonly ISshPromptHandler _handler;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshKeyboardInteractiveAuthenticationMethod"/> class.
	/// </summary>
	/// <param name="handler">What answers the questions.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public SshKeyboardInteractiveAuthenticationMethod(ISshPromptHandler handler)
	{
		ArgumentNullException.ThrowIfNull(handler);
		_handler = handler;
	}

	/// <summary>Gets the preferred submethods sent with the request.</summary>
	/// <value>Names separated by commas; empty, the default, for no preference.</value>
	public string Submethods { get; init; } = string.Empty;

	/// <inheritdoc/>
	public string Name => "keyboard-interactive";

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection => SshTransportProtections.Confidentiality | SshTransportProtections.ServerAuthentication;

	/// <inheritdoc/>
	/// <value>Any number: the method itself stops after the rounds its options allow.</value>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } =
	[
		new(INFORMATION_REQUEST, SentByServer: true, MaximumCount: int.MaxValue),
		new(INFORMATION_RESPONSE, SentByServer: false, MaximumCount: int.MaxValue),
	];

	/// <inheritdoc/>
	/// <exception cref="SshAuthenticationException">
	/// Thrown when the transport protects too little, the server asks in too many rounds, or the handler does not answer
	/// each question.
	/// </exception>
	public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if ((context.Protection & RequiredProtection) != RequiredProtection)
		{
			throw new SshAuthenticationException("Questions are answered only encrypted, to a server that proved its key.");
		}

		await context.SendRequestAsync(SshAuthenticationFields.KeyboardInteractive(Submethods), cancellationToken).ConfigureAwait(false);
		SshAuthenticationReply reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

		for (int round = 0; reply.Status == SshAuthenticationStatus.MethodMessage; round++)
		{
			SshPromptRound asked = SshAuthenticationMessages.ParseInformationRequest(reply.Message);

			// Gap AUT-G6.
			if (asked.Prompts.Count > context.Options.MaximumPrompts)
			{
				throw new SshException("The server asks more questions at once than are taken.") { DisconnectReason = SshDisconnectReason.ProtocolError };
			}

			if (round >= context.Options.MaximumPromptRounds)
			{
				throw new SshAuthenticationException("The server keeps asking questions.");
			}

			SshPromptRequest request = new() { HostName = context.HostName, Port = context.Port, UserName = context.UserName, Round = Shown(asked) };
			(context as SshClientAuthenticationContext)?.ListenWhileAnswering(INFORMATION_REQUEST);
			IReadOnlyList<char[]>? answers = await _handler.AnswerAsync(request, cancellationToken).ConfigureAwait(false);

			if (answers is null)
			{
				return;
			}

			await RespondAsync(context, answers, asked.Prompts.Count, cancellationToken).ConfigureAwait(false);
			reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Gets a round as it may be put before a user: the texts of the server with their controls escaped.</summary>
	private static SshPromptRound Shown(SshPromptRound asked) => new()
	{
		Name = SshPeerText.ForTerminal(asked.Name),
		Instruction = SshPeerText.ForTerminal(asked.Instruction),
		Prompts = [.. asked.Prompts.Select(static prompt => new SshPrompt(SshPeerText.ForTerminal(prompt.Text), prompt.Echo))],
	};

	private static async ValueTask RespondAsync(
		ISshClientAuthenticationContext context,
		IReadOnlyList<char[]> answers,
		int questions,
		CancellationToken cancellationToken)
	{
		try
		{
			if (answers.Count != questions || answers.Any(static answer => answer is null))
			{
				throw new SshAuthenticationException("The prompt handler did not answer each question.");
			}

			SshMessage response = SshAuthenticationMessages.InformationResponse(answers);

			try
			{
				await context.SendAsync(response, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				if (MemoryMarshal.TryGetArray(response.Body, out ArraySegment<byte> body))
				{
					CryptographicOperations.ZeroMemory(body);
				}
			}
		}
		finally
		{
			foreach (char[]? answer in answers)
			{
				Array.Clear(answer ?? []);
			}
		}
	}
}
