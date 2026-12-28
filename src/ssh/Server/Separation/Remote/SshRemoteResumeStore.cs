// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Remote;

/// <summary>
/// The keeper of resumable sessions as the network process has it: the monitor keeps them, and this accepts the client's
/// channel and carries what it brings. It holds no secret and no data of a session once the message is written.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 5.2, 6.5 and 6.10.</remarks>
internal sealed class SshRemoteResumeStore(SshRemoteAuthority authority, SshServerConnection server, ISshChannelOpenRequest client) : ISshServerResumeStore
{
	public async ValueTask StartAsync(ISshServerSessionOpenRequest request, uint replaySize, CancellationToken cancellationToken = default)
	{
		SshMonitorMessage reply = await authority.AskOfResumeAsync(new SshMonitorResumableOpen { ReplaySize = replaySize }, cancellationToken)
			.ConfigureAwait(false);

		if (reply is not SshMonitorResumable started)
		{
			throw Refusal(reply);
		}

		ArrayBufferWriter<byte> confirmation = new();
		new SshDataWriter(confirmation).WriteString(started.Secret);
		started.Erase();
		await authority.ServeResumableAsync(server, client, started.SessionId, confirmation.WrittenSpan.ToArray(), replaySize, attached: false, cancellationToken)
			.ConfigureAwait(false);
	}

	public async ValueTask AttachAsync(ISshServerSessionOpenRequest request, SshServerResumeAttach? attach, CancellationToken cancellationToken = default)
	{
		// What is no offer is sent as a guess, which the monitor counts, records and refuses as any other.
		SshMonitorAttach asked = attach is null
			? new SshMonitorAttach
			{
				Secrets = [RandomNumberGenerator.GetBytes(SshMonitorMaximum.SECRET)],
				NextSecret = RandomNumberGenerator.GetBytes(SshMonitorMaximum.SECRET),
			}
			: new SshMonitorAttach
			{
				Secrets = [.. attach.Secrets.Select(static secret => secret.ToArray())],
				NextSecret = attach.NextSecret.ToArray(),
				ClientRead = attach.ClientRead,
			};
		SshMonitorMessage reply = await authority.AskOfResumeAsync(asked, cancellationToken).ConfigureAwait(false);

		if (reply is not SshMonitorAttached attached)
		{
			throw Refusal(reply);
		}

		ArrayBufferWriter<byte> confirmation = new();
		new SshDataWriter(confirmation).WriteUInt64(attached.Accepted);
		await authority.ServeResumableAsync(server, client, attached.SessionId, confirmation.WrittenSpan.ToArray(), attached.ReplaySize, attached: true, cancellationToken)
			.ConfigureAwait(false);
	}

	[SuppressMessage("Style", "IDE0072:Add missing cases", Justification = "Every other answer is a failure of the server.")]
	private static SshChannelOpenException Refusal(SshMonitorMessage reply)
	{
		SshMonitorRefused? refused = reply as SshMonitorRefused;

		return new SshChannelOpenException(refused?.Description is { Length: > 0 } description ? description : "The session cannot be served now.")
		{
			FailureReason = refused?.Reason switch
			{
				SshMonitorRefusal.Denied => SshChannelOpenFailureReason.AdministrativelyProhibited,
				SshMonitorRefusal.Unreachable => SshChannelOpenFailureReason.ConnectFailed,
				SshMonitorRefusal.Unsupported => SshChannelOpenFailureReason.UnknownChannelType,
				_ => SshChannelOpenFailureReason.ResourceShortage,
			},
		};
	}
}
