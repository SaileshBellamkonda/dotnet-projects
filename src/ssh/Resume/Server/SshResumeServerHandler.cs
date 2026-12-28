// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Resume.Server;

/// <summary>
/// Takes the channels of the resume type: it reads what the client sent and has the keeper of the sessions start one or
/// attach to one.
/// </summary>
/// <remarks>Specification: RFC 4252 section 6; RFC 4254 section 5.1; RFC 8308 sections 2.5 and 3.3.</remarks>
internal sealed class SshResumeServerHandler(ISshServerResumeStore store) : ISshServerSessionChannelHandler, ISshUserScoped
{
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

		SshResumeOpen? open = SshResumeOpen.Parse(session.Data.Span);
		ISshServerResumeStore keeper = session.ResumeStore ?? store;

		if (open is { Attach: null })
		{
			await keeper.StartAsync(session, open.ReplaySize, cancellationToken).ConfigureAwait(false);

			return;
		}

		try
		{
			await keeper.AttachAsync(session, open?.Attach, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			Erase(open?.Attach);
		}
	}

	// The keeper holds digests only, and this side nothing once the session is over.
	private static void Erase(SshServerResumeAttach? attach)
	{
		if (attach is null)
		{
			return;
		}

		foreach (ReadOnlyMemory<byte> secret in attach.Secrets.Append(attach.NextSecret))
		{
			if (System.Runtime.InteropServices.MemoryMarshal.TryGetArray(secret, out ArraySegment<byte> array))
			{
				CryptographicOperations.ZeroMemory(array);
			}
		}
	}

	// Without flow control the sizes of a session would bound nothing.
	private static bool Supports(ISshConnection connection) =>
		connection is ISshDroppableConnection { IsFlowControlled: true }
		&& connection.PeerExtensions.TryGetValue(SshResumeNames.EXTENSION, out ReadOnlyMemory<byte> value)
		&& value.Span.SequenceEqual("1"u8);
}
