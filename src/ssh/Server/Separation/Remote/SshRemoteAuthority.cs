// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;

using GoldBull.Ssh.Algorithms;
using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Separation.Protocol;

#pragma warning disable GBSSH007 // The proof of host keys serves the experimental rotation hook.

namespace GoldBull.Ssh.Server.Separation.Remote;

/// <summary>The authority of a connection in its network process: each operation is asked of the monitor.</summary>
/// <remarks>
/// <para>
/// It decides nothing. It holds no host key and no secret, and the monitor verifies, judges and records on its own, so what
/// this process says changes nothing of who the user is or what is allowed.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5 to 9; RFC 4253 sections 7 to 9; RFC 4254 sections 5 to 7.
/// </para>
/// </remarks>
internal sealed partial class SshRemoteAuthority : ISshServerAuthority
{
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "CloseLink disposes it, after the last message.")]
	private readonly SshMonitorLink _link;
	private readonly SshMonitorSettings _settings;
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "CloseLink disposes it.")]
	private readonly CancellationTokenSource _closing = new();
	private readonly CancellationToken _closingToken;
	private byte[] _offer = [];
	private byte[] _sessionId = [];
	private SshAuthorityState _state;
	private (SshDisconnectReason Reason, string Description)? _told;

	// Done once the client has been sent what the monitor answered to its latest authentication request.
	private volatile Task _answered = Task.CompletedTask;

	// The disconnect the monitor asked for, which waits for that.
	private volatile Task _disconnecting = Task.CompletedTask;

	/// <summary>Initializes a new instance of the <see cref="SshRemoteAuthority"/> class.</summary>
	/// <param name="channel">The channel to the monitor, which the caller owns.</param>
	/// <param name="settings">What the monitor said of the connection.</param>
	public SshRemoteAuthority(Stream channel, SshMonitorSettings settings)
	{
		ArgumentNullException.ThrowIfNull(settings);
		_settings = settings;
		_closingToken = _closing.Token;
		_link = new SshMonitorLink(channel, TakeAsync, Register);
		HostPublicKeys = [.. settings.HostKeys.Select(static blob => PublicKey(blob))];
	}

	/// <summary>Gets or sets what ends the connection when the monitor says so.</summary>
	public Action<SshDisconnectReason, string>? Disconnected { get; set; }

	/// <summary>Gets or sets what sends the client a global request the server's process asks for.</summary>
	public Func<SshRequest, CancellationToken, ValueTask<SshRequestReply>>? Requested { get; set; }

	/// <inheritdoc />
	public ReadOnlyMemory<byte> SessionId => _sessionId;

	/// <inheritdoc />
	public SshAuthorityState State => _state;

	/// <inheritdoc />
	public SshAuthenticatedUser? User { get; private set; }

	/// <inheritdoc />
	public IReadOnlyList<SshPublicKey> HostPublicKeys { get; }

	/// <inheritdoc />
	public EndPoint? ReportedRemoteEndPoint => null;

	/// <summary>Reads what the monitor sends until it closes the channel, then ends every stream.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when nothing more is read.</returns>
	public async Task RunAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			await _link.RunAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// The monitor closes the channel right after its last answer, which the client is to get all the same.
			await AnsweredAsync().ConfigureAwait(false);
			// Before the end of the channel is told of, so that the client is given the monitor's reason.
			await _disconnecting.ConfigureAwait(false);
			EndStreams();
		}
	}

	/// <summary>Asks for the KEXINIT of the next exchange, which the transport takes without waiting.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once it is held.</returns>
	public async ValueTask PrepareOfferAsync(CancellationToken cancellationToken = default) =>
		_offer = await AskAsync(new SshMonitorKexInit(), cancellationToken).ConfigureAwait(false) is SshMonitorKexInitReply reply
			? reply.ServerInit
			: throw Failed(SshDisconnectReason.KeyExchangeFailed, "The monitor gave no offer.");

	/// <inheritdoc />
	public ReadOnlyMemory<byte> CreateKexInit() => _offer;

	/// <inheritdoc />
	public async ValueTask<SshKeyExchangeResult> RunAsync(
		SshServerKeyExchangeRequest request,
		ISshKeyExchangeChannel channel,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(channel);
		SshMonitorMessage next = new SshMonitorKexStart
		{
			ClientIdentification = request.ClientIdentification.ToArray(),
			ClientInit = request.ClientInit.ToArray(),
		};

		try
		{
			while (true)
			{
				using SshMonitorExchange exchange = await _link.OpenAsync(next, cancellationToken).ConfigureAwait(false);
				SshMonitorMessage reply;

				while ((reply = await exchange.ReadAsync(cancellationToken).ConfigureAwait(false)) is SshMonitorKexSend send)
				{
					await channel.SendAsync(send.Payload, cancellationToken).ConfigureAwait(false);
				}

				switch (reply)
				{
					case SshMonitorDone:
						ReadOnlyMemory<byte> payload = await channel.ReceiveAsync(cancellationToken).ConfigureAwait(false);
						next = new SshMonitorKexMessage { Payload = payload.ToArray() };
						break;
					case SshMonitorKexDone done:
						if (_sessionId.Length == 0)
						{
							_sessionId = done.ExchangeHash;
						}

						await PrepareOfferAsync(cancellationToken).ConfigureAwait(false);

						return new SshKeyExchangeResult
						{
							SharedSecret = done.SharedSecret,
							ExchangeHash = done.ExchangeHash,
							HostKeyBlob = done.HostKeyBlob,
							HostKeySignature = done.HostKeySignature,
						};
					default:
						throw Failed(SshDisconnectReason.KeyExchangeFailed, "The monitor did not complete the key exchange.");
				}
			}
		}
		catch (IOException exception)
		{
			// The monitor's reason, so that the client is told it.
			throw Lost(exception);
		}
	}

	/// <inheritdoc />
	public async ValueTask<IReadOnlyList<ReadOnlyMemory<byte>>?> ProveAsync(
		SshHostKeyProofForm form,
		IReadOnlyList<ReadOnlyMemory<byte>> keys,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(keys);
		SshMonitorHostKeyProof request = new() { Form = (byte)form, Keys = [.. keys.Select(static key => key.ToArray())] };

		return await AskAsync(request, cancellationToken).ConfigureAwait(false) is SshMonitorHostKeyProofReply reply
			? [.. reply.Proofs.Select(static proof => (ReadOnlyMemory<byte>)proof)]
			: null;
	}

	/// <inheritdoc />
	public void Close() => _state = SshAuthorityState.Closing;

	/// <summary>Ends what waits for the client; the channel stays usable until <see cref="CloseLink"/>.</summary>
	public void Dispose()
	{
		_state = SshAuthorityState.Closing;

		if (!_closing.IsCancellationRequested)
		{
			_closing.Cancel();
		}
	}

	/// <summary>Releases the link once nothing more is said to the monitor.</summary>
	public void CloseLink()
	{
		Dispose();
		_link.Dispose();
		_closing.Dispose();
	}

	/// <summary>Tells the monitor the address a front end says the client has, which it records as reported.</summary>
	/// <param name="client">The address.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the operation.</returns>
	public async ValueTask ReportClientAsync(IPEndPoint client, CancellationToken cancellationToken = default) =>
		await _link.PostAsync(
			new SshMonitorReport
			{
				Fields =
				[
					new SshMonitorField { Name = "remoteAddress", Value = client.Address.ToString() },
					new SshMonitorField { Name = "remotePort", Value = client.Port.ToString(CultureInfo.InvariantCulture) },
				],
			},
			cancellationToken).ConfigureAwait(false);

	/// <summary>Tells the monitor that the connection ended.</summary>
	/// <param name="reason">Why, or <see langword="null"/> when nobody said.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once it is said.</returns>
	public async ValueTask LeaveAsync(SshDisconnectReason? reason, CancellationToken cancellationToken = default) =>
		await _link.PostAsync(new SshMonitorDisconnect { Reason = (uint)(reason ?? SshDisconnectReason.ByApplication) }, cancellationToken)
			.ConfigureAwait(false);

	private static SshPublicKey PublicKey(byte[] blob)
	{
		// RFC 4253 section 6.6: the blob starts with the name of the key type.
		int length = blob.Length < sizeof(uint) ? 0 : (int)Math.Min(System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(blob), blob.Length - sizeof(uint));

		return new SshPublicKey { KeyType = System.Text.Encoding.ASCII.GetString(blob.AsSpan(sizeof(uint), length)), Blob = blob };
	}

	private static SshException Failed(SshDisconnectReason reason, string message) => new(message) { DisconnectReason = reason };

	private Exception Lost(IOException exception) =>
		_told is (SshDisconnectReason reason, var description) ? Failed(reason, description) : exception;

	/// <summary>Gets or sets what holds the idle limit of the connection while the monitor decides.</summary>
	public Func<ISshIdleHold?>? Held { get; set; }

	// A request the monitor may hold for an approval before it answers.
	private async ValueTask<SshMonitorMessage> AskDecisionAsync(SshMonitorMessage request, CancellationToken cancellationToken = default)
	{
		using ISshIdleHold? pending = Held?.Invoke();
		SshMonitorMessage reply = await AskAsync(request, cancellationToken).ConfigureAwait(false);

		// Whether an approver was asked is not said here; a hold that did not outlast the limit is no activity anyway.
		if (reply is not SshMonitorRefused)
		{
			pending?.Allow();
		}

		return reply;
	}

	// A request that one reply answers.
	private async ValueTask<SshMonitorMessage> AskAsync(SshMonitorMessage request, CancellationToken cancellationToken)
	{
		try
		{
			using SshMonitorExchange exchange = await _link.OpenAsync(request, cancellationToken).ConfigureAwait(false);

			return await exchange.ReadAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (IOException exception)
		{
			throw Lost(exception);
		}
		finally
		{
			// What holds a secret was written.
			request.Erase();
		}
	}
}
