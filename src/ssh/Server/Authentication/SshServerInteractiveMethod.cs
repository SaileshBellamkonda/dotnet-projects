// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>The <c>keyboard-interactive</c> method: an authenticator asks questions and judges the answers.</summary>
/// <remarks>
/// <para>
/// The answers are often passwords, so the method needs an encrypted connection, as the password method does. A request
/// that fails is held back for the failure delay, whatever failed it; one that the client abandons is not. Every answer
/// is overwritten with zeros when the conversation ends.
/// </para>
/// <para>
/// A response with another number of answers than there are questions fails the request, and one that cannot be read
/// ends the connection, whatever the authenticator makes of the exception it gets.
/// </para>
/// <para>
/// Specification: RFC 4256 sections 3.1 to 3.4.
/// </para>
/// </remarks>
internal sealed class SshServerInteractiveMethod(
	ISshInteractiveAuthenticator authenticator,
	TimeSpan failureDelay,
	TimeProvider timeProvider,
	ILogger? logger = null) : ISshServerAuthenticationMethod
{
	private const byte INFORMATION_REQUEST = 60;
	private const byte INFORMATION_RESPONSE = 61;

	/// <inheritdoc />
	public string Name => "keyboard-interactive";

	/// <inheritdoc />
	public SshTransportProtections RequiredProtection => SshTransportProtections.Confidentiality;

	/// <inheritdoc />
	/// <value>Any number of rounds: the authenticator decides how often it asks, and only an asked answer is taken.</value>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } =
	[
		new SshMessageDeclaration(INFORMATION_REQUEST, SentByServer: true, MaximumCount: int.MaxValue),
		new SshMessageDeclaration(INFORMATION_RESPONSE, SentByServer: false, MaximumCount: int.MaxValue),
	];

	/// <inheritdoc />
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The authenticator is a plug-in; its failure fails the request.")]
	public async ValueTask<SshServerAuthenticationResult> AuthenticateAsync(
		ISshServerAuthenticationContext context,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		SshKeyboardInteractiveFields fields = SshAuthenticationFields.ParseKeyboardInteractive(context.RequestFields.Span);
		Conversation conversation = new(context, fields.Submethods);
		bool passed;

		try
		{
			passed = await authenticator.AuthenticateAsync(conversation, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested
			&& exception is not SshException { DisconnectReason: not null })
		{
			passed = false;

			// What the client caused is not a failure of the authenticator.
			if (!conversation.Mismatched && conversation.Interrupted is null)
			{
				SshServerLog.PluginFailed(logger, "interactive authenticator", SshServerTelemetry.ErrorType(exception));
			}
		}
		finally
		{
			conversation.End();
		}

		conversation.Interrupted?.Throw();

		if (passed && !conversation.Mismatched)
		{
			return new SshServerAuthenticationResult { Decision = SshServerAuthenticationDecision.Accepted };
		}

		await Task.Delay(failureDelay, timeProvider, cancellationToken).ConfigureAwait(false);

		return new SshServerAuthenticationResult();
	}

	private sealed class Conversation(ISshServerAuthenticationContext context, string submethods) : ISshInteractiveConversation
	{
		private readonly List<char[]> _answers = [];
		private int _asking;
		private volatile bool _over;

		public string UserName => context.UserName;

		public EndPoint? RemoteEndPoint => context.RemoteEndPoint;

		public string Submethods => submethods;

		/// <summary>Gets what ended the exchange with the client itself, which the authenticator cannot undo.</summary>
		public ExceptionDispatchInfo? Interrupted { get; private set; }

		public bool Mismatched { get; private set; }

		public async ValueTask<IReadOnlyList<char[]>> AskAsync(SshPromptRound round, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(round);

			// One round is outstanding at a time.
			if (_over || Interlocked.Exchange(ref _asking, 1) != 0)
			{
				throw new InvalidOperationException("The conversation is over, or a round of it is not answered yet.");
			}

			try
			{
				IReadOnlyList<char[]> answers = await ExchangeAsync(SshAuthenticationMessages.InformationRequest(round), cancellationToken)
					.ConfigureAwait(false);

				if (answers.Count != round.Prompts.Count)
				{
					Mismatched = true;

					throw new SshException("The number of answers does not fit the questions.");
				}

				return answers;
			}
			finally
			{
				Volatile.Write(ref _asking, 0);
			}
		}

		public void End()
		{
			_over = true;

			foreach (char[] answer in _answers)
			{
				Array.Clear(answer);
			}
		}

		private async ValueTask<IReadOnlyList<char[]>> ExchangeAsync(SshMessage request, CancellationToken cancellationToken)
		{
			try
			{
				await context.SendAsync(request, cancellationToken).ConfigureAwait(false);
				SshMessage response = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

				try
				{
					IReadOnlyList<char[]> answers = SshAuthenticationMessages.ParseInformationResponse(response);
					_answers.AddRange(answers);

					return answers;
				}
				finally
				{
					if (MemoryMarshal.TryGetArray(response.Body, out ArraySegment<byte> body))
					{
						Array.Clear(body.Array!, body.Offset, body.Count);
					}
				}
			}
			catch (Exception exception)
			{
				Interrupted = ExceptionDispatchInfo.Capture(exception);

				throw;
			}
		}
	}
}
