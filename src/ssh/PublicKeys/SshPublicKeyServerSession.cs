// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Protocol.Packets;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// The server side of one channel of the subsystem: it reads the requests and writes the answers. What a request does is
/// decided by what answers it, which is <see cref="SshPublicKeyOperations"/>, in this process or in the monitor.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4819 sections 3 to 5; RFC 7076 sections 3 to 6.
/// </para>
/// </remarks>
internal sealed class SshPublicKeyServerSession(
	int offeredVersion,
	int maximumPacketLength,
	int maximumAttributes,
	Func<SshPublicKeyCall, CancellationToken, ValueTask<SshPublicKeyAnswer>> answer)
{
	private const int LOWEST_VERSION = 2;

	/// <summary>Makes a session whose requests are carried out here.</summary>
	public SshPublicKeyServerSession(
		string userName,
		int offeredVersion,
		SshPublicKeySubsystemOptions options,
		ISshAuthorizedKeyStore keys,
		ISshRegistry registry,
		SshPublicKeyGates gates,
		ILogger? logger,
		ISshAuditRecorder? audit = null)
		: this(
			offeredVersion,
			options.MaximumPacketLength,
			options.MaximumAttributesPerRequest,
			(call, cancellationToken) =>
				new SshPublicKeyOperations(userName, options, keys, registry, gates, logger, audit).AnswerAsync(call, cancellationToken))
	{
	}

	public async Task RunAsync(Stream stream, CancellationToken cancellationToken)
	{
		await SshPublicKeyPackets.WriteAsync(stream, SshPublicKeyPackets.Version(offeredVersion), cancellationToken).ConfigureAwait(false);

		// Gap KEY-G6.
		if (await SshPublicKeyPackets.ReadAsync(stream, maximumPacketLength, cancellationToken).ConfigureAwait(false) is not { } first)
		{
			return;
		}

		uint? asked = PeerVersion(first);

		if (asked is null or < LOWEST_VERSION)
		{
			// Gap KEY-G16.
			SshPublicKeyStatus refusal = asked is null ? SshPublicKeyStatus.GeneralFailure : SshPublicKeyStatus.VersionNotSupported;
			await SendStatusAsync(stream, refusal, cancellationToken).ConfigureAwait(false);

			return;
		}

		int version = (int)Math.Min(asked.Value, (uint)offeredVersion);

		while (await SshPublicKeyPackets.ReadAsync(stream, maximumPacketLength, cancellationToken).ConfigureAwait(false) is { } packet)
		{
			SshPublicKeyAnswer answered = await answer(Read(packet, version), cancellationToken).ConfigureAwait(false);

			if (answered.Status == SshPublicKeyStatus.Success)
			{
				foreach (ArrayBufferWriter<byte> entry in answered.Entries)
				{
					await SshPublicKeyPackets.WriteAsync(stream, entry, cancellationToken).ConfigureAwait(false);
				}
			}

			await SendStatusAsync(stream, answered.Status, cancellationToken).ConfigureAwait(false);
		}
	}

	// A request that cannot be read keeps its name, so that a refused change is still recorded.
	private SshPublicKeyCall Read(byte[] packet, int version)
	{
		string name = string.Empty;

		try
		{
			name = new SshDataReader(packet).ReadName();

			return new SshPublicKeyCall(name, version, SshPublicKeyRequest.Parse(packet, version, maximumAttributes));
		}
		catch (SshException)
		{
			return new SshPublicKeyCall(name, version, Request: null);
		}
	}

	// The version of a version packet, or null for anything else.
	private static uint? PeerVersion(ReadOnlySpan<byte> packet)
	{
		try
		{
			SshDataReader reader = new(packet);

			return reader.ReadName() == SshPublicKeyWireNames.VERSION ? reader.ReadUInt32() : null;
		}
		catch (SshException)
		{
			return null;
		}
	}

	// The description says no more than the code: nothing of the request is echoed.
	private static ValueTask SendStatusAsync(Stream stream, SshPublicKeyStatus status, CancellationToken cancellationToken) =>
		SshPublicKeyPackets.WriteAsync(stream, SshPublicKeyPackets.Status(status, status.ToString()), cancellationToken);
}
