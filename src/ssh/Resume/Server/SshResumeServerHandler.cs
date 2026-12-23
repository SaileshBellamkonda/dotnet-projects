// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Resume.Server;

/// <summary>Takes the channels of the resume type: it starts sessions that can be resumed and attaches to them.</summary>
/// <remarks>Specification: RFC 4252 section 6; RFC 4254 section 5.1; RFC 8308 sections 2.5 and 3.3.</remarks>
internal sealed class SshResumeServerHandler(SshResumeServerOptions options, TimeProvider time) : ISshServerSessionChannelHandler
{
	private const string PUBLIC_KEY = "publickey";
	private const string PASSWORD = "password";

	// The same for every refusal of a guess, so that it tells nothing about what exists.
	private const string REFUSED = "The session cannot be attached.";

	public string ChannelType => SshResumeNames.EXTENSION;

	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (request is not ISshServerSessionOpenRequest session || !Supports(session.Connection))
		{
			throw new SshChannelOpenException("The channel type is not offered on this connection.")
			{
				FailureReason = SshChannelOpenFailureReason.UnknownChannelType,
			};
		}

		SshResumeOpen open = SshResumeOpen.Parse(session.Data.Span) ?? throw await GuessedAsync(session, cancellationToken).ConfigureAwait(false);

		if (open.IsAttach)
		{
			await AttachAsync(session, open, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			await StartAsync(session, open, cancellationToken).ConfigureAwait(false);
		}
	}

	// Without flow control the sizes of a session would bound nothing.
	private static bool Supports(ISshConnection connection) =>
		connection is ISshDroppableConnection { IsFlowControlled: true }
		&& connection.PeerExtensions.TryGetValue(SshResumeNames.EXTENSION, out ReadOnlyMemory<byte> value)
		&& value.Span.SequenceEqual("1"u8);

	// Other methods let several people into one account, and the server does not keep who they were.
	private static bool NamesACredential(SshAuthenticatedUser user) =>
		user.Methods.Contains(PUBLIC_KEY, StringComparer.Ordinal)
		|| (user.Methods.Count == 1 && string.Equals(user.Methods[0], PASSWORD, StringComparison.Ordinal));

	private static SshChannelOpenException Failure(SshChannelOpenFailureReason reason, string message) => new(message)
	{
		FailureReason = reason,
	};

	private static SshChannelOpenException Prohibited() => Failure(SshChannelOpenFailureReason.AdministrativelyProhibited, REFUSED);

	private static SshChannelOpenException TryLater() =>
		Failure(SshChannelOpenFailureReason.ResourceShortage, "The session cannot be served now.");

	private async ValueTask<SshChannelOpenException> GuessedAsync(ISshServerSessionOpenRequest request, CancellationToken cancellationToken)
	{
		await request.RecordFailedAttemptAsync(cancellationToken).ConfigureAwait(false);
		await RefusedAsync(request, cancellationToken).ConfigureAwait(false);

		return Prohibited();
	}

	private async ValueTask RefusedAsync(ISshServerSessionOpenRequest request, CancellationToken cancellationToken) =>
		_ = await request.Audit
			.RecordAsync(
				new SshAuditEvent { Type = SshAuditEventTypes.SESSION_ATTACH_REFUSED, Time = time.GetUtcNow(), Outcome = SshAuditOutcome.Denied },
				cancellationToken)
			.ConfigureAwait(false);

	private async ValueTask StartAsync(ISshServerSessionOpenRequest request, SshResumeOpen open, CancellationToken cancellationToken)
	{
		if (open.ReplaySize < SshResumeOptions.MINIMUM_REPLAY_BUFFER_SIZE || open.ReplaySize > (uint)options.ReplayBufferSize)
		{
			throw Failure(SshChannelOpenFailureReason.ResourceShortage, "The replay size is not accepted.");
		}

		byte[] secret = NamesACredential(request.User) ? RandomNumberGenerator.GetBytes(SshResumeOpen.SECRET_LENGTH) : [];
		SshResumeServerSession session = new(
			options,
			time,
			request,
			(int)open.ReplaySize,
			secret.Length > 0 ? SHA256.HashData(secret) : []);

		if (session.Resumable && !session.TryAdmit())
		{
			throw Failure(SshChannelOpenFailureReason.ResourceShortage, "No further session can be resumed.");
		}

		SshResumeAttachment attachment = session.Attachment;
		ISshChannel channel;
		bool accepted = false;

		try
		{
			session.Start(request);
			ArrayBufferWriter<byte> confirmation = new();
			new SshDataWriter(confirmation).WriteString(secret);
			channel = await request.AcceptAsync(
				new SshChannelOptions
				{
					Data = confirmation.WrittenSpan.ToArray(),
					WindowSize = open.ReplaySize,
					RequestHandlers = session.Hosted.RequestHandlers,
				},
				cancellationToken).ConfigureAwait(false);
			accepted = true;
		}
		finally
		{
			// The digest is all the server keeps.
			CryptographicOperations.ZeroMemory(secret);

			if (!accepted)
			{
				await session.EndSessionAsync("refused", orderly: false).ConfigureAwait(false);
			}
		}

		await session.ServeAsync(attachment, channel, 0).ConfigureAwait(false);
	}

	private async ValueTask AttachAsync(ISshServerSessionOpenRequest request, SshResumeOpen open, CancellationToken cancellationToken)
	{
		// The secret and the authentication come first, so that nobody else can have an approval asked for.
		SshResumeServerSession session = request.Sessions.Use(sessions =>
			sessions.OfType<SshResumeServerSession>().FirstOrDefault(candidate => candidate.Matches(request.User, open)))
			?? throw await GuessedAsync(request, cancellationToken).ConfigureAwait(false);

		SshResumeAttachment seen = session.Attachment;

		if (ReferenceEquals(seen.Request.Connection, request.Connection) || !session.Hosted.HasProgram)
		{
			throw TryLater();
		}

		SshSessionAttachDecision decision = await request.AuthorizeAttachAsync(session.Hosted, cancellationToken).ConfigureAwait(false);

		if (decision != SshSessionAttachDecision.Allowed)
		{
			await RefusedAsync(request, cancellationToken).ConfigureAwait(false);

			if (decision == SshSessionAttachDecision.Refused)
			{
				await session.EndSessionAsync("policy", orderly: false).ConfigureAwait(false);
			}

			throw decision == SshSessionAttachDecision.Unavailable ? TryLater() : Prohibited();
		}

		SshAuditEvent attached = new()
		{
			Type = SshAuditEventTypes.SESSION_ATTACHED,
			Time = time.GetUtcNow(),
			Outcome = SshAuditOutcome.Success,
			Properties = new Dictionary<string, string>(StringComparer.Ordinal) { ["previousConnectionId"] = seen.Request.ConnectionId },
		};

		// An attach that cannot be written does not happen.
		if (!await request.Audit.RecordAsync(attached, cancellationToken).ConfigureAwait(false))
		{
			throw TryLater();
		}

		if (session.Switch(request, open) is not { } switched)
		{
			throw await GuessedAsync(request, cancellationToken).ConfigureAwait(false);
		}

		if (!switched.Served)
		{
			await RefusedAsync(request, cancellationToken).ConfigureAwait(false);
			await session.EndSessionAsync("replay-lost", orderly: false).ConfigureAwait(false);

			throw Failure(SshChannelOpenFailureReason.ConnectFailed, "Data that was not received can no longer be sent.");
		}

		// The session still looked connected: the old connection is treated as lost, without a word to it.
		if (switched.Previous.Request.Connection is ISshDroppableConnection { IsEnded: false } previous)
		{
			await previous.DropAsync().ConfigureAwait(false);
		}

		ISshChannel channel;
		bool accepted = false;

		try
		{
			IReadOnlyList<ISshChannelRequestHandler> handlers = request.Attach(session.Hosted);
			ArrayBufferWriter<byte> confirmation = new();
			new SshDataWriter(confirmation).WriteUInt64(switched.Read);
			channel = await request.AcceptAsync(
				new SshChannelOptions
				{
					Data = confirmation.WrittenSpan.ToArray(),
					WindowSize = (uint)session.ReplaySize,
					RequestHandlers = handlers,
				},
				cancellationToken).ConfigureAwait(false);
			accepted = true;
		}
		finally
		{
			if (!accepted)
			{
				await session.AcceptFailedAsync(switched.Next).ConfigureAwait(false);
			}
		}

		await session.ServeAsync(switched.Next, channel, open.ClientRead).ConfigureAwait(false);
	}
}
