// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Remote;

// The client's side of authentication: each request goes to the monitor as typed, and what the monitor answers goes to the
// client. The monitor verifies every proof; nothing here says who the user is.
// Specification: RFC 4252 sections 5 to 9; RFC 4256 section 3; RFC 4462 section 3.
internal sealed partial class SshRemoteAuthority
{
	private const string AUTHENTICATION_SERVICE = "ssh-userauth";
	private const byte METHOD_MESSAGE = 60;
	private const byte LAST_METHOD_MESSAGE = 79;

	private static readonly TimeSpan AnswerTime = TimeSpan.FromSeconds(2);

	/// <inheritdoc />
	public async Task<SshAuthenticatedUser> AuthenticateAsync(
		ISshAuthorityConversation conversation,
		Action<SshAuthenticatedUser>? loggedIn,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(conversation);

		try
		{
			return await RequestsAsync(conversation, loggedIn, cancellationToken).ConfigureAwait(false);
		}
		catch (SshException exception) when (exception.DisconnectReason is SshDisconnectReason reason && !conversation.Closed.IsCompleted)
		{
			// The client is told why, as in one process.
			await conversation.DisconnectAsync(reason, cancellationToken: CancellationToken.None).ConfigureAwait(false);

			throw;
		}
	}

	private async Task<SshAuthenticatedUser> RequestsAsync(
		ISshAuthorityConversation conversation,
		Action<SshAuthenticatedUser>? loggedIn,
		CancellationToken cancellationToken)
	{
		if (await conversation.AcceptServiceAsync(cancellationToken).ConfigureAwait(false) != AUTHENTICATION_SERVICE)
		{
			throw new SshDisconnectedException("Only the authentication service can start before authentication.")
			{
				DisconnectReason = SshDisconnectReason.ServiceNotAvailable,
			};
		}

		if (_settings.Banner.Length > 0)
		{
			await conversation.SendAsync(SshAuthenticationMessages.Banner(_settings.Banner), cancellationToken).ConfigureAwait(false);
		}

		(string User, string Service, bool Unreadable)? named = null;
		SshAuthenticationRequest? request = null;
		List<string> passed = [];

		while (true)
		{
			SshMessage message = await conversation.ReceiveAsync(cancellationToken).ConfigureAwait(false);
			SshMonitorMessage asked;

			if (message.Number == SshMessageNumbers.USERAUTH_REQUEST)
			{
				request = SshAuthenticationMessages.ParseRequest(message);
				(string, string, bool) names = (request.UserName ?? "", request.ServiceName, request.UserName is null);

				if (named != names)
				{
					SshMonitorAuthBegin begin = new() { UserName = names.Item1, ServiceName = names.Item2, UnreadableName = names.Item3 };
					_ = await AskAsync(begin, cancellationToken).ConfigureAwait(false);
					named = names;
				}

				asked = AsTyped(request);
			}
			else
			{
				asked = request is not null && message.Number is >= METHOD_MESSAGE and <= LAST_METHOD_MESSAGE
					? Continued(request.MethodName, message)
					: throw Failed(SshDisconnectReason.ProtocolError, "A message came before authentication.");
			}

			try
			{
				if (await AnsweredAsync(conversation, asked, request!, passed, cancellationToken).ConfigureAwait(false) is { } user)
				{
					User = user;
					_state = SshAuthorityState.LoggedIn;
					loggedIn?.Invoke(user);

					return user;
				}
			}
			finally
			{
				// The message can hold a password or an answer to a prompt.
				Zero(message.Body);
				asked.Erase();
			}
		}
	}

	// A client that leaves ends the wait for the monitor, which then stops what it verifies.
	private async Task<SshAuthenticatedUser?> AnsweredAsync(
		ISshAuthorityConversation conversation,
		SshMonitorMessage asked,
		SshAuthenticationRequest request,
		List<string> passed,
		CancellationToken cancellationToken)
	{
		using CancellationTokenSource gone = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		// Set before the request goes out, so that a disconnect behind its answer finds it.
		TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_answered = answered.Task;
		Task<SshAuthenticatedUser?> answering = AnswerAsync(conversation, asked, request, passed, gone.Token).AsTask();

		try
		{
			if (await Task.WhenAny(answering, conversation.Closed).ConfigureAwait(false) != answering)
			{
				await gone.CancelAsync().ConfigureAwait(false);
			}

			SshAuthenticatedUser? user = await answering.ConfigureAwait(false);

			// A disconnect behind the answer ends the authentication here, ahead of whatever the client sends next.
			if (user is null && _told is (SshDisconnectReason reason, var description))
			{
				throw Failed(reason, description);
			}

			return user;
		}
		catch (IOException exception)
		{
			throw Lost(exception);
		}
		finally
		{
			answered.SetResult();
		}
	}

	// Fields that cannot be read go as they are: the authority judges them, as it does in one process, where a method that
	// is not offered is refused without reading them.
	private static SshMonitorMessage AsTyped(SshAuthenticationRequest request)
	{
		try
		{
			return Typed(request);
		}
		catch (SshException)
		{
			return new SshMonitorAuthCustom { Method = request.MethodName, Fields = request.MethodFields.ToArray() };
		}
	}

	private static void Zero(ReadOnlyMemory<byte> secret)
	{
		if (System.Runtime.InteropServices.MemoryMarshal.TryGetArray(secret, out ArraySegment<byte> segment))
		{
			CryptographicOperations.ZeroMemory(segment);
		}
	}

	// A boolean and strings are read without being decoded, so that a password is not copied into characters.
	private static byte[] Take(ref ReadOnlySpan<byte> fields)
	{
		if (fields.Length < sizeof(uint) || BinaryPrimitives.ReadUInt32BigEndian(fields) > fields.Length - sizeof(uint))
		{
			throw Failed(SshDisconnectReason.ProtocolError, "An authentication message ends too early.");
		}

		int length = (int)BinaryPrimitives.ReadUInt32BigEndian(fields);
		byte[] taken = fields.Slice(sizeof(uint), length).ToArray();
		fields = fields[(sizeof(uint) + length)..];

		return taken;
	}

	private static SshMonitorMessage Typed(SshAuthenticationRequest request)
	{
		ReadOnlySpan<byte> fields = request.MethodFields.Span;

		switch (request.MethodName)
		{
			case "publickey":
				SshPublicKeyFields key = SshAuthenticationFields.ParsePublicKey(fields);

				return key.Signature is { } signature
					? new SshMonitorAuthPublicKey { Algorithm = key.Algorithm, KeyBlob = key.PublicKey.ToArray(), Signature = signature.ToArray() }
					: new SshMonitorAuthKeyQuery { Algorithm = key.Algorithm, KeyBlob = key.PublicKey.ToArray() };
			case "hostbased":
				SshHostBasedFields host = SshAuthenticationFields.ParseHostBased(fields);

				return new SshMonitorAuthHostBased
				{
					Algorithm = host.Algorithm,
					KeyBlob = host.HostKey.ToArray(),
					ClientHost = host.ClientHostName,
					ClientUser = host.ClientUserName,
					Signature = host.Signature.ToArray(),
				};
			case "password":
				if (fields.IsEmpty)
				{
					throw Failed(SshDisconnectReason.ProtocolError, "An authentication message ends too early.");
				}

				bool change = fields[0] != 0;
				ReadOnlySpan<byte> rest = fields[1..];
				byte[] password = Take(ref rest);

				return new SshMonitorAuthPassword { Change = change, Password = password, NewPassword = change ? Take(ref rest) : [] };
			case "keyboard-interactive":
				SshKeyboardInteractiveFields interactive = SshAuthenticationFields.ParseKeyboardInteractive(fields);

				return new SshMonitorAuthInteractive { Language = interactive.LanguageTag, Submethods = interactive.Submethods };
			case "gssapi-with-mic":
				return new SshMonitorAuthGss { Step = SshMonitorGssStep.Start, Data = fields.ToArray() };
			default:
				return new SshMonitorAuthCustom { Method = request.MethodName, Fields = fields.ToArray() };
		}
	}

	private static SshMonitorMessage Continued(string method, SshMessage message)
	{
		ReadOnlySpan<byte> body = message.Body.Span;

		if (method == "keyboard-interactive" && message.Number == 61 && body.Length >= sizeof(uint))
		{
			uint count = BinaryPrimitives.ReadUInt32BigEndian(body);
			ReadOnlySpan<byte> rest = body[sizeof(uint)..];

			// An answer takes its length at least.
			if (count > rest.Length / sizeof(uint))
			{
				throw Failed(SshDisconnectReason.ProtocolError, "An authentication message ends too early.");
			}

			byte[][] answers = new byte[count][];

			for (int index = 0; index < answers.Length; index++)
			{
				answers[index] = Take(ref rest);
			}

			return new SshMonitorAuthInteractiveAnswer { Answers = answers };
		}

		if (method == "gssapi-with-mic")
		{
			// RFC 4462: token 61, exchange complete 63, error token 65, integrity code 66.
			SshMonitorGssStep step = message.Number switch
			{
				61 => SshMonitorGssStep.Token,
				63 => SshMonitorGssStep.Complete,
				65 => SshMonitorGssStep.ErrorToken,
				66 => SshMonitorGssStep.MessageIntegrityCode,
				_ => throw Failed(SshDisconnectReason.ProtocolError, "A message is not one of the method."),
			};

			return new SshMonitorAuthGss { Step = step, Data = body.ToArray() };
		}

		return new SshMonitorAuthCustom { Method = method, Number = message.Number, Fields = body.ToArray() };
	}

	// The replies of one request; the user when it logged the client in.
	private async ValueTask<SshAuthenticatedUser?> AnswerAsync(
		ISshAuthorityConversation conversation,
		SshMonitorMessage asked,
		SshAuthenticationRequest request,
		List<string> passed,
		CancellationToken cancellationToken)
	{
		using SshMonitorExchange exchange = await _link.OpenAsync(asked, cancellationToken).ConfigureAwait(false);

		while (true)
		{
			SshMonitorMessage reply = await exchange.ReadAsync(cancellationToken).ConfigureAwait(false);

			switch (reply)
			{
				case SshMonitorAuthContinue next:
					await conversation.SendAsync(new SshMessage(next.Number, next.Data), cancellationToken).ConfigureAwait(false);
					break;
				case SshMonitorDone:
					return null;
				case SshMonitorAuthPrompt prompt:
					SshPromptRound round = new()
					{
						Name = prompt.Name,
						Instruction = prompt.Instruction,
						Prompts = [.. prompt.Prompts.Select(static item => new SshPrompt(item.Text, item.Echo))],
					};
					await conversation.SendAsync(SshAuthenticationMessages.InformationRequest(round), cancellationToken).ConfigureAwait(false);

					return null;
				case SshMonitorAuthResult { Outcome: SshMonitorAuthOutcome.Success } success:
					await conversation.SendAsync(SshAuthenticationMessages.Success(), cancellationToken).ConfigureAwait(false);
					passed.Add(request.MethodName);

					return new SshAuthenticatedUser { UserName = success.UserName, Methods = [.. passed] };
				case SshMonitorAuthResult { Outcome: SshMonitorAuthOutcome.KeyAccepted }:
					SshPublicKeyFields key = SshAuthenticationFields.ParsePublicKey(request.MethodFields.Span);
					await conversation.SendAsync(SshAuthenticationMessages.PublicKeyAccepted(key.Algorithm, key.PublicKey), cancellationToken)
						.ConfigureAwait(false);

					return null;
				case SshMonitorAuthResult { Outcome: SshMonitorAuthOutcome.PasswordChangeRequired } change:
					await conversation.SendAsync(SshAuthenticationMessages.PasswordChangeRequest(change.Prompt), cancellationToken)
						.ConfigureAwait(false);

					return null;
				case SshMonitorAuthResult result:
					if (result.Outcome == SshMonitorAuthOutcome.PartialSuccess)
					{
						passed.Add(request.MethodName);
					}

					await conversation.SendAsync(
						SshAuthenticationMessages.Failure(result.Methods, result.Outcome == SshMonitorAuthOutcome.PartialSuccess),
						cancellationToken).ConfigureAwait(false);

					return null;
				default:
					throw Failed(SshDisconnectReason.ByApplication, "The monitor refused the authentication.");
			}
		}
	}
}
