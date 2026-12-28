// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Channels;

using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol;
using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// What the authentication reads and writes: each message it sends becomes a reply to the request it answers.
// Specification: RFC 4252 section 5; RFC 4256 section 3.
internal sealed partial class SshMonitorDispatcher
{
	private const string AUTHENTICATION_SERVICE = "ssh-userauth";

	// The state machine admits a request only after the reply to the one before it, so one place is enough.
	private readonly Channel<Turn> _turns = Channel.CreateBounded<Turn>(1);
	private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private SshAuthenticatedUser? _user;

	// The request the authentication took and has not answered; only the authentication itself uses it.
	private Turn? _turn;

	// Kept apart from the other work, since the key exchange starts it beside the read loop.
	private Task _authentication = Task.CompletedTask;

	private void StartAuthentication(CancellationToken cancellationToken) => _authentication = AuthenticateAsync(cancellationToken);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "However the authentication fails, the connection ends the same way.")]
	private async Task AuthenticateAsync(CancellationToken cancellationToken)
	{
		await Task.Yield();
		using Activity? span = SshServerTelemetry.StartAuthentication();

		try
		{
			_ = await _authority.AuthenticateAsync(new Conversation(this), user =>
				{
					_user = user;
					_ = span?.SetTag("ssh.auth.method", string.Join(',', user.Methods));
					LoggedIn?.Invoke(user);
					WatchIdle();
				},
				cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// The connection ends; a client that had not logged in by then has not authenticated.
			if (_user is null)
			{
				SshServerTelemetry.Fail(span, typeof(SshDisconnectedException).FullName!, Reason ?? EndedBy);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			SshServerTelemetry.Fail(span, SshServerTelemetry.ErrorType(exception), exception is SshException failed ? failed.DisconnectReason : null);

			// One that names a reason was told to the process already, which this finds closed.
			if (!cancellationToken.IsCancellationRequested)
			{
				await DisconnectAsync(SshDisconnectReason.ByApplication, "The authentication failed.").ConfigureAwait(false);
			}
		}
	}

	private void EndConversation() => _ = _closed.TrySetResult();

	private void EraseWaiting()
	{
		while (_turns.Reader.TryRead(out Turn? turn))
		{
			Zero(turn.Message);
		}
	}

	private static void Zero(SshMessage message)
	{
		if (MemoryMarshal.TryGetArray(message.Body, out ArraySegment<byte> body))
		{
			CryptographicOperations.ZeroMemory(body);
		}
	}

	private async ValueTask<SshMessage> ReceiveTurnAsync(CancellationToken cancellationToken)
	{
		// A request that is still unanswered when the next message is wanted waits for the client.
		if (_turn is { } unanswered)
		{
			_turn = null;
			_states.AwaitClient();
			await SendAsync(new SshMonitorDone { Correlation = unanswered.Correlation }, cancellationToken).ConfigureAwait(false);
		}

		_turn = await _turns.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);

		return _turn.Message;
	}

	private async ValueTask AnswerAsync(SshMessage message, CancellationToken cancellationToken)
	{
		// The network process has the banner from its settings.
		if (message.Number == SshMessageNumbers.USERAUTH_BANNER)
		{
			return;
		}

		Turn turn = _turn ?? throw new InvalidOperationException("No request waits for an answer.");

		switch (message.Number)
		{
			case SshMessageNumbers.USERAUTH_FAILURE:
				SshAuthenticationFailure failure = SshAuthenticationMessages.ParseFailure(message);
				await ResultAsync(
					turn,
					new SshMonitorAuthResult
					{
						Outcome = failure.PartialSuccess ? SshMonitorAuthOutcome.PartialSuccess : SshMonitorAuthOutcome.Failure,
						Methods = [.. failure.Methods],
					},
					cancellationToken).ConfigureAwait(false);
				break;
			case SshMessageNumbers.USERAUTH_SUCCESS:
				// The state moves before the process learns of it, and only for the name the request was for.
				if (_user is not { } user || !_states.CompleteLogin(turn.UserName))
				{
					throw new SshDisconnectedException("The connection is closing.") { DisconnectReason = SshDisconnectReason.ByApplication };
				}

				_turn = null;
				await SendAsync(
					new SshMonitorAuthResult { Correlation = turn.Correlation, Outcome = SshMonitorAuthOutcome.Success, UserName = user.UserName },
					cancellationToken).ConfigureAwait(false);
				break;
			default:
				await MethodMessageAsync(turn, message, cancellationToken).ConfigureAwait(false);
				break;
		}
	}

	private async ValueTask MethodMessageAsync(Turn turn, SshMessage message, CancellationToken cancellationToken)
	{
		switch (turn.Type)
		{
			case SshMonitorMessageType.AuthKeyQuery or SshMonitorMessageType.AuthPublicKey:
				await ResultAsync(turn, new SshMonitorAuthResult { Outcome = SshMonitorAuthOutcome.KeyAccepted }, cancellationToken)
					.ConfigureAwait(false);
				break;
			case SshMonitorMessageType.AuthPassword:
				string prompt = SshAuthenticationMessages.ParsePasswordChangeRequest(message).Prompt;
				await ResultAsync(
					turn,
					new SshMonitorAuthResult { Outcome = SshMonitorAuthOutcome.PasswordChangeRequired, Prompt = prompt },
					cancellationToken).ConfigureAwait(false);
				break;
			case SshMonitorMessageType.AuthInteractive or SshMonitorMessageType.AuthInteractiveAnswer:
				SshPromptRound round = SshAuthenticationMessages.ParseInformationRequest(message);
				_turn = null;
				_states.AwaitClient();
				await SendAsync(
					new SshMonitorAuthPrompt
					{
						Correlation = turn.Correlation,
						Name = round.Name,
						Instruction = round.Instruction,
						Prompts = [.. round.Prompts.Select(static item => new SshMonitorPrompt { Text = item.Text, Echo = item.Echo })],
					},
					cancellationToken).ConfigureAwait(false);
				break;
			default:
				// A method may send several before it waits.
				await SendAsync(
					new SshMonitorAuthContinue { Correlation = turn.Correlation, Number = message.Number, Data = message.Body.ToArray() },
					cancellationToken).ConfigureAwait(false);
				break;
		}
	}

	private ValueTask ResultAsync(Turn turn, SshMonitorAuthResult result, CancellationToken cancellationToken)
	{
		_turn = null;
		_states.CompleteRequest();
		result.Correlation = turn.Correlation;

		return SendAsync(result, cancellationToken);
	}

	// One request for authentication, as the message the authentication reads.
	private sealed record Turn(uint Correlation, SshMonitorMessageType Type, string UserName, SshMessage Message);

	// The service request is the network process's business: authentication starts with the first request.
	private sealed class Conversation(SshMonitorDispatcher owner) : ISshAuthorityConversation
	{
		public Task Closed => owner._closed.Task;

		public ValueTask<string> AcceptServiceAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(AUTHENTICATION_SERVICE);

		public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default) =>
			owner.AnswerAsync(message, cancellationToken);

		public ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default) => owner.ReceiveTurnAsync(cancellationToken);

		public ValueTask DisconnectAsync(SshDisconnectReason reason, string? description = null, CancellationToken cancellationToken = default) =>
			owner.DisconnectAsync(reason, description ?? "");
	}
}
