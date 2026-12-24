// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

// Extension negotiation, and the compression that authentication success switches on.
// Specification: RFC 8308 sections 2 and 3; draft-miller-secsh-compression-delayed-00 section 3.
public sealed partial class SshTransport
{
	// The reading flow knows which transport it reads for, so that a callback on it can dispose that transport.
	private static readonly AsyncLocal<SshTransport?> ReadingFlow = new();

	// Fixed by the first exchange.
	private bool _peerWantsExtensions;
	private bool _extensionSlot;
	private bool _successMustFollow;
	private ReadOnlyMemory<byte> _ownDelay;
	private ReadOnlyMemory<byte> _ownFlowControl;
	private readonly TaskCompletionSource _extensionsReceived = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private DelayedChoice? _delayChoice;

	// Set while this side, having offered delay-compression, may not start a key exchange yet.
	private TaskCompletionSource? _trigger;

	// The negotiated names, for a method that starts only after authentication.
	private string _sendCompression = SshCompressionNames.NONE;
	private string _receiveCompression = SshCompressionNames.NONE;

	private volatile bool _authenticated;

	// Set by the client's reading flow when the success arrives, ahead of the write that acts on it.
	private bool _successReceived;
	private volatile bool _awaitingReply;
	private volatile bool _newCompressDue;
	private volatile bool _decompressionDue;

	// Gap TRN-G20.
	private void NoteExtensionIndicator(SshKeyExchangeInit client, SshKeyExchangeInit server) =>
		_peerWantsExtensions = (IsServer ? client : server).KeyExchangeAlgorithms.Contains(SshExtensionInfo.Indicator(!IsServer));

	/// <summary>Builds the extension information to send after the first NEWKEYS.</summary>
	/// <returns>The payload, or <see langword="null"/> when nothing is to be sent.</returns>
	private byte[]? BuildExtensionInfo(SshNegotiatedAlgorithms algorithms)
	{
		if (!_options.ExtensionNegotiation || !_peerWantsExtensions)
		{
			return null;
		}

		Dictionary<string, ReadOnlyMemory<byte>> values = new(StringComparer.Ordinal);
		SshExtensionContext context = new() { IsServer = IsServer, SessionId = SessionId, Algorithms = algorithms };

		foreach (ISshExtension extension in _options.Extensions)
		{
			if (extension.GetValue(context) is ReadOnlyMemory<byte> value)
			{
				values.TryAdd(extension.Name, value);
			}
		}

		if (IsServer)
		{
			string signatureAlgorithms = string.Join(',', _options.Registry.PublicKeyAlgorithms.Names);
			values.TryAdd(SshExtensionInfo.SERVER_SIGNATURE_ALGORITHMS, Encoding.ASCII.GetBytes(signatureAlgorithms));
		}

		if (values.TryGetValue(SshDelayCompression.EXTENSION_NAME, out _ownDelay))
		{
			_trigger = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		}

		values.TryGetValue(SshExtensionInfo.NO_FLOW_CONTROL, out _ownFlowControl);

		return values.Count > 0 ? new SshExtensionInfo { Extensions = values }.ToPayload() : null;
	}

	private void ReceiveExtensionInfo(ReadOnlySpan<byte> payload)
	{
		bool first = _extensionSlot;
		_extensionSlot = false;

		// RFC 8308 section 2.4: right after the first NEWKEYS, or from a server right before USERAUTH_SUCCESS.
		if (!_options.ExtensionNegotiation || _successMustFollow || !(first || (!IsServer && !IsPeerAuthenticated)))
		{
			throw Violation("Extension information is not expected now.");
		}

		_successMustFollow = !first;
		PeerExtensions = SshExtensionInfo.Parse(payload).Extensions;
		_extensionsReceived.TrySetResult();
		_delayChoice = null;

		if (!_ownDelay.IsEmpty && PeerExtensions.TryGetValue(SshDelayCompression.EXTENSION_NAME, out ReadOnlyMemory<byte> peer))
		{
			(string clientToServer, string serverToClient) = SshDelayCompression.Negotiate(
				(IsServer ? peer : _ownDelay).Span,
				(IsServer ? _ownDelay : peer).Span,
				_options.Registry,
				_serverOrderFirst);
			_delayChoice = new DelayedChoice(clientToServer, serverToClient);
		}
	}

	/// <summary>Sets what to call when a key exchange starts, which may be at any time and on any thread.</summary>
	internal Action? ExchangeStarted { private get; set; }

	/// <summary>Gets a value indicating whether a key exchange is under way.</summary>
	internal bool IsExchangingKeys => Volatile.Read(ref _exchange) is not null;

	/// <summary>Gets the logger of the transport, which the layers above it share.</summary>
	internal ILogger? Logger => _options.Logger;

	/// <summary>Gets a task that completes when the peer's first extension information has arrived, if it ever does.</summary>
	internal Task ExtensionsReceived => _extensionsReceived.Task;

	/// <summary>Gets the largest packet this side takes, which also bounds what it asks the peer to send.</summary>
	internal int MaximumPacketLength => _options.Limits.MaximumPacketLength;

	/// <summary>Gets a value indicating whether both sides agreed to leave out channel flow control.</summary>
	/// <remarks>RFC 8308 section 3.3: both send <c>s</c> or <c>p</c>, and at least one sends <c>p</c>.</remarks>
	internal bool IsFlowControlDisabled
	{
		get
		{
			static bool Is(ReadOnlyMemory<byte> value, char choice) => value.Length == 1 && value.Span[0] == choice;
			static bool IsChoice(ReadOnlyMemory<byte> value) => Is(value, 'p') || Is(value, 's');

			return IsChoice(_ownFlowControl)
				&& PeerExtensions.TryGetValue(SshExtensionInfo.NO_FLOW_CONTROL, out ReadOnlyMemory<byte> peer)
				&& IsChoice(peer)
				&& (Is(_ownFlowControl, 'p') || Is(peer, 'p'));
		}
	}

	/// <summary>Notes a message that is not extension information and may not stand where that was.</summary>
	private void LeaveExtensionPosition(byte number)
	{
		// The message itself takes the position, and a peer may end the connection at any time.
		if (number is SshMessageNumbers.EXT_INFO or SshMessageNumbers.DISCONNECT)
		{
			return;
		}

		_extensionSlot = false;

		if (_successMustFollow && number != SshMessageNumbers.USERAUTH_SUCCESS)
		{
			throw Violation("A server's later extension information comes right before the authentication success.");
		}

		_successMustFollow = false;
	}

	private void ChangeCompression(string name)
	{
		_sendCompression = name;
		_compressor?.Dispose();
		_compressor = StartsLater(name) && !_authenticated ? null : Find(_options.Registry.Compressions, name).CreateCompressor();
	}

	private void ChangeDecompression(string name)
	{
		_receiveCompression = name;
		_decompressor?.Dispose();
		_decompressor = StartsLater(name) && !IsPeerAuthenticated ? null : Find(_options.Registry.Compressions, name).CreateDecompressor();
		_decompressionDue = false;
		_newCompressDue = false;
	}

	private bool StartsLater(string name) => Find(_options.Registry.Compressions, name).StartsAfterAuthentication;

	// draft-miller-secsh-compression-delayed-00 section 3: the server cannot tell which packets of the client came
	// before its success arrived. So the client, with a request unanswered, sends nothing but what belongs to it; and the
	// server's success waits for a running exchange, whose NEWKEYS from the client could be compressed or not.
	// Gap ALG-G9.
	private bool IsHeldForAuthentication(byte number)
	{
		if (_authenticated)
		{
			return false;
		}

		return IsServer
			? number == SshMessageNumbers.USERAUTH_SUCCESS
				&& Volatile.Read(ref _exchange) is not null
				&& (StartsLater(_sendCompression) || StartsLater(_receiveCompression))
			: _awaitingReply
				&& number is SshMessageNumbers.USERAUTH_REQUEST or >= SshMessageNumbers.GLOBAL_REQUEST
				&& StartsLater(_sendCompression);
	}

	/// <summary>
	/// Prepares for the server's USERAUTH_SUCCESS before it is written, since the client can answer as soon as it is on
	/// the wire.
	/// </summary>
	// Gap TRN-G45.
	private void AcceptAuthentication()
	{
		if (_delayChoice is null)
		{
			_decompressionDue = true;
		}
		else
		{
			_newCompressDue = true;
		}

		_authenticated = true;
	}

	/// <summary>Switches on the sending side's compression and allows exchanges. The caller holds the sending lock.</summary>
	// Gap ALG-G10.
	private void StartAfterAuthentication()
	{
		string? name = _delayChoice is { } choice
			? (IsServer ? choice.ServerToClient : choice.ClientToServer)
			: StartsLater(_sendCompression) ? _sendCompression : null;

		if (name is not null)
		{
			// A new compressor also where the method stays the same: RFC 8308 section 3.2 resets its state.
			_compressor?.Dispose();
			_compressor = Find(_options.Registry.Compressions, name).CreateCompressor();
		}

		_trigger?.TrySetResult();
		_trigger = null;
	}

	/// <summary>Starts a delayed method on the server's receiving side, on the reading flow.</summary>
	private void StartDelayedDecompression()
	{
		if (!_decompressionDue)
		{
			return;
		}

		_decompressionDue = false;

		if (StartsLater(_receiveCompression))
		{
			_decompressor?.Dispose();
			_decompressor = Find(_options.Registry.Compressions, _receiveCompression).CreateDecompressor();
		}
	}

	private void ReceiveNewCompress()
	{
		if (!_newCompressDue || _delayChoice is not { } choice)
		{
			throw Violation("NEWCOMPRESS is not expected now.");
		}

		_newCompressDue = false;
		_decompressor?.Dispose();
		_decompressor = Find(_options.Registry.Compressions, choice.ClientToServer).CreateDecompressor();
	}

	/// <summary>Acts on the replies to authentication, before the layers above see them. For the client.</summary>
	private void ReceiveAuthentication(byte number)
	{
		bool succeeded = number == SshMessageNumbers.USERAUTH_SUCCESS;
		bool replied = succeeded
			|| number == SshMessageNumbers.USERAUTH_FAILURE
			|| number is >= SshMessageNumbers.AUTHENTICATION_METHOD_FIRST and <= SshMessageNumbers.AUTHENTICATION_METHOD_LAST;

		if (IsServer || IsPeerAuthenticated || !replied)
		{
			return;
		}

		if (succeeded)
		{
			// The server compresses from its next packet on.
			string? receiving = _delayChoice?.ServerToClient ?? (StartsLater(_receiveCompression) ? _receiveCompression : null);

			if (receiving is not null)
			{
				_decompressor?.Dispose();
				_decompressor = Find(_options.Registry.Compressions, receiving).CreateDecompressor();
			}
		}

		_successReceived = succeeded;
		bool delayed = _delayChoice is not null;

		Post(async cancellationToken =>
		{
			_awaitingReply = false;

			if (succeeded)
			{
				_authenticated = true;

				// NEWCOMPRESS goes out under the old compression, and ahead of anything a caller sends from now on.
				if (delayed)
				{
					await WriteAsync(SshTransportMessages.NewCompress(), cancellationToken).ConfigureAwait(false);
				}

				StartAfterAuthentication();
			}

			ResumeSending();
			await StartDueExchangeLockedAsync(cancellationToken).ConfigureAwait(false);
		});
	}

	// The server knows when it has written the success; the client when it has read it.
	private bool IsPeerAuthenticated => _authenticated || _successReceived;

	private sealed record DelayedChoice(string ClientToServer, string ServerToClient);
}
