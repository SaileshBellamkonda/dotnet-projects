// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH010 // The transport applies the hooks; the mark is for those who implement them.

using System.Diagnostics.CodeAnalysis;
using System.IO.Pipelines;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

// Turning a client away before there is a transport.
// Specification: RFC 4253 sections 4.2, 6 and 11.1.
public sealed partial class SshTransport
{
	private const int MAXIMUM_DISCARDED = 64 * 1024;

	// How long a refused peer is given to close first.
	private static readonly TimeSpan LingerTime = TimeSpan.FromSeconds(1);

	/// <summary>
	/// Turns a client away before any key exchange: sends the identification and SSH_MSG_DISCONNECT in clear and closes
	/// the carrier.
	/// </summary>
	/// <remarks>
	/// What the peer sends meanwhile is read and dropped for a moment, so that closing does not reset the connection
	/// and lose the message. A peer that is gone or does not read is no failure. Where the options hold an identification
	/// extension, the peer has shown nothing yet and is sent nothing: the carrier is only closed.
	/// </remarks>
	/// <param name="carrier">The accepted carrier; the call disposes it, also when it fails.</param>
	/// <param name="options">The options, for the identification and the clock; no host key is used.</param>
	/// <param name="reason">The reason.</param>
	/// <param name="description">The description, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the carrier is closed.</returns>
	/// <exception cref="ArgumentNullException">Thrown when the carrier or the options are <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the reason is reserved.</exception>
	/// <exception cref="OperationCanceledException">Thrown when the token is cancelled.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A carrier is a plug-in, and the client is turned away either way.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	public static async ValueTask RefuseAsync(
		ISshCarrier carrier,
		SshServerTransportOptions options,
		SshDisconnectReason reason,
		string? description = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(carrier);

		try
		{
			ArgumentNullException.ThrowIfNull(options);
			byte[] payload = SshTransportMessages.Disconnect(reason, description ?? string.Empty);

			if (options.Extensions.OfType<ISshIdentificationExtension>().Any())
			{
				return;
			}

			try
			{
				await SayAndCloseAsync(carrier, options, payload, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception) when (!cancellationToken.IsCancellationRequested)
			{
				// The client is turned away with or without the message.
			}

			cancellationToken.ThrowIfCancellationRequested();
		}
		finally
		{
			await carrier.DisposeAsync().ConfigureAwait(false);
		}
	}

	private static async ValueTask SayAndCloseAsync(ISshCarrier carrier, SshServerTransportOptions options, byte[] payload, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = new(CloseTimeout, options.TimeProvider);
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
		PipeWriter output = PipeWriter.Create(carrier.Stream, new StreamPipeWriterOptions(leaveOpen: true));
		SshIdentification identification = options.Identification ?? LibraryIdentification();

		await SshIdentificationExchange.SendAsync(output, [identification.ToLine()], limit.Token).ConfigureAwait(false);
		await new SshPacketWriter(output).WriteAsync(payload, limit.Token).ConfigureAwait(false);
		await carrier.CompleteWritesAsync(limit.Token).ConfigureAwait(false);

		using CancellationTokenSource linger = new(LingerTime, options.TimeProvider);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(linger.Token, limit.Token);
		byte[] discarded = new byte[1024];
		int total = 0;
		int read;

		do
		{
			read = await carrier.Stream.ReadAsync(discarded, either.Token).ConfigureAwait(false);
			total += read;
		}
		while (read > 0 && total < MAXIMUM_DISCARDED);
	}
}
