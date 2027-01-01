// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using GoldBull.NetTiller.Protocol.Snmp.Codec;
using GoldBull.NetTiller.Protocol.Snmp.Transport;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>One user's conversation with one agent: discovery, time synchronization and the requests themselves (RFC 3414 sections 3 and 4).</summary>
/// <remarks>
/// <para>
/// The level of a request is that of the user, and no report lowers it. A reply is used only if its message identifier is one of the operation, its code verifies when it has one, and its time is inside the
/// window; anything else is dropped as if it had not arrived. An unauthenticated report only says what failed: it never sets the boots or the time.
/// </para>
/// <para>The engine identifier of a discovery is provisional until a reply is accepted under it. Operations may run at the same time.</para>
/// <para>A failure of the security model keeps its NetTiller exception type and says which it is with <see cref="SnmpUsmFailureExtensions.UsmFailure"/>.</para>
/// </remarks>
internal sealed class UsmSession : IDisposable
{
	// usmStats (RFC 3414 section 5); the arc after it names the counter.
	private static readonly SnmpOid _usmStats = new("1.3.6.1.6.3.15.1.1");

	private readonly Lock _gate = new();

	private readonly ISnmpExchange _exchange;

	private readonly UsmUser _user;

	private readonly byte[] _userName;

	private readonly SnmpOptions _options;

	private readonly UsmKeyCache _keys;

	private readonly IUsmAlgorithmProvider _algorithms;

	private readonly IUsmPrivacy? _privacy;

	private readonly UsmEngineState _engine;

	private readonly SnmpLimits _receiveLimits;

	private SnmpLimits _sendLimits;

	private bool _isConfirmed;

	private bool _isDisposed;

	// The localized keys of one engine.
	private byte[] _keyEngine = [];

	private byte[] _authKey = [];

	private byte[] _privKey = [];

	/// <summary>Initializes a conversation.</summary>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The user has privacy without authentication.</exception>
	public UsmSession(
		ISnmpExchange exchange, UsmUser user, SnmpOptions options, SnmpLimits limits, UsmKeyCache keys, IUsmAlgorithmProvider algorithms, TimeProvider timeProvider)
	{
		ArgumentNullException.ThrowIfNull(exchange);
		ArgumentNullException.ThrowIfNull(user);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(limits);
		ArgumentNullException.ThrowIfNull(keys);
		ArgumentNullException.ThrowIfNull(algorithms);
		if (user.PrivProtocol != SnmpPrivProtocol.None && user.AuthProtocol == SnmpAuthProtocol.None)
		{
			throw new ArgumentException("Privacy is not used without authentication.", nameof(user));
		}

		_exchange = exchange;
		_user = user;
		_userName = Encoding.UTF8.GetBytes(user.Name);
		_options = options;
		_receiveLimits = limits;
		_sendLimits = limits;
		_keys = keys;
		_algorithms = algorithms;
		_engine = new UsmEngineState(timeProvider);
		_privacy = user.PrivProtocol switch
		{
			SnmpPrivProtocol.Aes128 => new UsmAesPrivacy(),
			SnmpPrivProtocol.Des => new UsmDesPrivacy(),
			_ => null,
		};
	}

	/// <summary>Sends a request and returns the response, discovering and synchronizing with the engine first when that is needed.</summary>
	/// <param name="request">The request; every transmission gets a request identifier of its own, so the one given is not used.</param>
	/// <param name="retries">How often the request itself is sent again; discovery and synchronization take <see cref="SnmpOptions.Retries"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response PDU.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The request is longer than the send limit, which the agent's messages may have lowered; it was not sent.</exception>
	/// <exception cref="DeviceUnsupportedException">The user needs an algorithm that is off or that the platform lacks; nothing was sent.</exception>
	/// <exception cref="DeviceAuthenticationException">The agent refused the user, the code, the level or the time.</exception>
	/// <exception cref="DeviceProtocolException">The agent's report or engine identifier is not one to go on with.</exception>
	/// <exception cref="DeviceReadTimeoutException">No reply that could be used arrived in time.</exception>
	public async Task<SnmpPdu> SendAsync(SnmpPdu request, int retries, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		UsmLegacyPolicy.EnsureUsable(_user, _options, _algorithms);
		EnsureNotLocked();

		bool isConfirmed;
		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_isDisposed, this);
			isConfirmed = _isConfirmed;
		}

		if (!isConfirmed)
		{
			await DiscoverAsync(cancellationToken).ConfigureAwait(false);
		}

		byte[] engineId = _engine.EngineId.ToArray();
		(byte[] authKey, byte[] privKey) = Keys(engineId);
		try
		{
			bool isAuthenticated = _user.AuthProtocol != SnmpAuthProtocol.None;
			if (isAuthenticated && !_engine.IsSynchronized)
			{
				// Never the request itself, so that a change is not made while only the time is wanted.
				Reply synchronized = await ExchangeAsync(
					new SnmpPdu(SnmpPduType.GetRequest, 0, 0, 0, []), engineId, authKey, [], _options.Retries, cancellationToken).ConfigureAwait(false);
				if (synchronized.Report is { } refused && FailureOf(refused) != SnmpUsmFailure.NotInTimeWindow)
				{
					throw Refusal(refused);
				}
			}

			for (bool isRepeated = false; ; isRepeated = true)
			{
				Reply reply = await ExchangeAsync(request, engineId, authKey, privKey, retries, cancellationToken).ConfigureAwait(false);
				if (reply.Report is not { } report)
				{
					return reply.Pdu;
				}

				if (isRepeated || FailureOf(report) != SnmpUsmFailure.NotInTimeWindow)
				{
					throw Refusal(report);
				}
			}
		}
		finally
		{
			CryptographicOperations.ZeroMemory(authKey);
			CryptographicOperations.ZeroMemory(privKey);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		lock (_gate)
		{
			_isDisposed = true;
			CryptographicOperations.ZeroMemory(_authKey);
			CryptographicOperations.ZeroMemory(_privKey);
			_keyEngine = [];
		}
	}

	private void EnsureNotLocked()
	{
		if (_engine.Boots == int.MaxValue)
		{
			throw new DeviceAuthenticationException("The boots of the agent's engine are at their maximum. It needs a new engine identifier or new secrets.")
				.Classified(SnmpUsmFailure.EngineBootsExhausted);
		}
	}

	private async Task DiscoverAsync(CancellationToken cancellationToken)
	{
		SnmpV3Message? answer = null;
		_ = await _exchange.ExchangeAsync(
			id => SnmpV3Message.Discovery(id, id, _receiveLimits.MaxReceiveSize).Encode(_receiveLimits, out _),
			(datagram, ids) =>
			{
				SnmpV3Message message = SnmpV3Message.Decode(datagram, _receiveLimits);
				if (!ids.Contains(message.MessageId) || message.Report is null)
				{
					return false;
				}

				answer = message;
				return true;
			},
			_options.Retries,
			cancellationToken).ConfigureAwait(false);

		ReadOnlySpan<byte> engineId = answer!.Security.EngineId.Span; // the exchange returns only what the matcher took
		if (FailureOf(answer.Report!) != SnmpUsmFailure.UnknownEngineId || engineId.Length < 5 || !engineId.ContainsAnyExcept((byte)0x00) || !engineId.ContainsAnyExcept((byte)0xFF))
		{
			throw new DeviceProtocolException("The agent did not answer discovery with an engine identifier.").Classified(SnmpUsmFailure.InvalidDiscovery);
		}

		lock (_gate)
		{
			// Another operation may have confirmed an engine meanwhile, which a later answer must not replace.
			if (!_isConfirmed)
			{
				_engine.Learn(engineId);
			}
		}
	}

	// The keys of the engine as copies, which the operation clears; another engine replaces the kept ones.
	private (byte[] Auth, byte[] Priv) Keys(byte[] engineId)
	{
		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_isDisposed, this);
			if (engineId.AsSpan().SequenceEqual(_keyEngine))
			{
				return ([.. _authKey], [.. _privKey]);
			}
		}

		byte[] auth = _user.AuthProtocol == SnmpAuthProtocol.None ? [] : Localize(_user.AuthPassword.Span, engineId);
		byte[] priv = _privacy is null ? [] : Localize(_user.PrivPassword.Span, engineId);
		lock (_gate)
		{
			if (!_isDisposed)
			{
				CryptographicOperations.ZeroMemory(_authKey);
				CryptographicOperations.ZeroMemory(_privKey);
				(_keyEngine, _authKey, _privKey) = (engineId, [.. auth], [.. priv]);
			}
		}

		return (auth, priv);
	}

	// RFC 3826 section 1.2: the privacy password is localized with the authentication hash too.
	private byte[] Localize(ReadOnlySpan<byte> password, byte[] engineId)
	{
		byte[] userKey = _keys.GetUserKey(_user.AuthProtocol, password);
		try
		{
			return UsmKeyLocalizer.Localize(_user.AuthProtocol, userKey, engineId);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(userKey);
		}
	}

	// One exchange at the level that the keys give.
	private async Task<Reply> ExchangeAsync(SnmpPdu pdu, byte[] engineId, byte[] authKey, byte[] privKey, int retries, CancellationToken cancellationToken)
	{
		SnmpMessageBits level = (authKey.Length > 0 ? SnmpMessageBits.Authenticated : SnmpMessageBits.None)
			| (privKey.Length > 0 ? SnmpMessageBits.Private : SnmpMessageBits.None);
		Reply? taken = null;
		_ = await _exchange.ExchangeAsync(
			id => Request(pdu with { RequestId = id }, engineId, level, authKey, privKey),
			(datagram, ids) => (taken = Take(datagram, ids, engineId, level, authKey, privKey)) is not null,
			retries,
			cancellationToken).ConfigureAwait(false);

		Reply reply = taken!; // the exchange returns only what the matcher took
		if (reply.IsLocked)
		{
			EnsureNotLocked();
		}

		return reply;
	}

	private byte[] Request(SnmpPdu pdu, byte[] engineId, SnmpMessageBits level, byte[] authKey, byte[] privKey)
	{
		SnmpLimits limits;
		lock (_gate)
		{
			limits = _sendLimits;
		}

		bool isAuthenticated = level.HasFlag(SnmpMessageBits.Authenticated);
		bool isPrivate = level.HasFlag(SnmpMessageBits.Private);
		(int boots, int time) = isAuthenticated ? _engine.Now : default;

		byte[] salt = [];
		byte[] encrypted = [];
		SnmpScopedPdu scoped = new(engineId, default, pdu);
		if (isPrivate)
		{
			salt = new byte[8];
			_privacy!.NextSalt(boots, salt); // a privacy key means the user has a privacy protocol
			encrypted = scoped.Encrypt(_privacy, privKey, boots, time, salt, limits);
		}

		SnmpV3Message message = new()
		{
			MessageId = pdu.RequestId,
			MaxSize = _receiveLimits.MaxReceiveSize,
			Bits = level | SnmpMessageBits.Reportable,
			Security = new UsmSecurityParameters
			{
				EngineId = engineId,
				EngineBoots = boots,
				EngineTime = time,
				UserName = _userName,
				AuthParameters = isAuthenticated ? new byte[UsmAuthenticator.MacLength(_user.AuthProtocol)] : default,
				PrivacyParameters = salt,
			},
			ScopedPdu = isPrivate ? null : scoped,
			EncryptedPdu = encrypted,
		};

		byte[] datagram = message.Encode(limits, out int authOffset);
		if (isAuthenticated)
		{
			UsmAuthenticator.Sign(_user.AuthProtocol, authKey, datagram, authOffset);
		}

		return datagram;
	}

	// Gives the reply when the datagram is one to act on, in the order of RFC 3414 section 3.2, and nothing otherwise.
	private Reply? Take(ReadOnlyMemory<byte> datagram, IReadOnlyList<int> ids, byte[] engineId, SnmpMessageBits level, byte[] authKey, byte[] privKey)
	{
		SnmpV3Message message = SnmpV3Message.Decode(datagram, _receiveLimits);

		// Before any cryptography, so that a stray datagram costs none and cannot move the time.
		if (!ids.Contains(message.MessageId))
		{
			return null;
		}

		SnmpMessageBits got = message.Bits & (SnmpMessageBits.Authenticated | SnmpMessageBits.Private);
		UsmSecurityParameters security = message.Security;
		bool isAuthenticated = got.HasFlag(SnmpMessageBits.Authenticated);
		bool isSameEngineAndUser = security.EngineId.Span.SequenceEqual(engineId) && security.UserName.Span.SequenceEqual(_userName);
		if (isAuthenticated)
		{
			if (authKey.Length == 0 || !isSameEngineAndUser
				|| !UsmAuthenticator.Verify(_user.AuthProtocol, authKey, datagram.Span, message.AuthOffset, security.AuthParameters.Length))
			{
				return null;
			}

			if (!_engine.TryAccept(security.EngineBoots, security.EngineTime))
			{
				// An old message is a replay, except that an engine at its last boots can send no other.
				return _engine.Boots == int.MaxValue ? new Reply(new SnmpPdu(SnmpPduType.Report, 0, 0, 0, []), null, IsLocked: true) : null;
			}
		}

		SnmpScopedPdu scoped;
		if (got.HasFlag(SnmpMessageBits.Private))
		{
			if (privKey.Length == 0)
			{
				return null;
			}

			scoped = SnmpScopedPdu.Decrypt(_privacy!, privKey, message, _receiveLimits); // a privacy key means there is a protocol
		}
		else
		{
			scoped = message.ScopedPdu!; // a message without privacy has its PDU in the clear
		}

		SnmpReport? report = scoped.Pdu is { Type: SnmpPduType.Report, VarBinds: [SnmpVarBind first, ..] } ? new SnmpReport(first.Oid) : null;

		// A response must be what was asked for in every respect; a report may be below the level, as it only says what failed.
		bool isResponse = scoped.Pdu.Type == SnmpPduType.Response && got == level && isSameEngineAndUser && scoped.Pdu.RequestId == message.MessageId
			&& scoped.ContextEngineId.Span.SequenceEqual(engineId) && scoped.ContextName.IsEmpty;
		if (report is null && !isResponse)
		{
			return null;
		}

		if (isAuthenticated || isResponse)
		{
			lock (_gate)
			{
				_isConfirmed = true;
				_sendLimits = message.LimitSends(_sendLimits);
			}
		}

		return new Reply(scoped.Pdu, report, IsLocked: false);
	}

	private static SnmpUsmFailure FailureOf(SnmpReport report)
	{
		uint arc = report.Counter.StartsWith(_usmStats) && report.Counter.Arcs.Length > _usmStats.Arcs.Length ? report.Counter.Arcs.Span[_usmStats.Arcs.Length] : 0;
		return arc is >= (uint)SnmpUsmFailure.UnsupportedSecurityLevel and <= (uint)SnmpUsmFailure.DecryptionError ? (SnmpUsmFailure)arc : SnmpUsmFailure.UnknownReport;
	}

	private NetTillerException Refusal(SnmpReport report)
	{
		SnmpUsmFailure failure = FailureOf(report);
		if (failure == SnmpUsmFailure.UnknownEngineId)
		{
			// The next operation discovers again.
			lock (_gate)
			{
				_isConfirmed = false;
			}
		}

		// An unknown user and a wrong code are the agent judging the credentials, so they count toward a lockout limit.
		NetTillerException refusal = failure switch
		{
			SnmpUsmFailure.UnsupportedSecurityLevel => new DeviceAuthenticationException("The agent does not give the user the security level of the request."),
			SnmpUsmFailure.NotInTimeWindow => new DeviceAuthenticationException("The agent refused the time of the request again after synchronizing."),
			SnmpUsmFailure.UnknownUserName => new DeviceAuthenticationException("The agent does not know the user.") { IsDeviceRefusal = true },
			SnmpUsmFailure.WrongDigest => new DeviceAuthenticationException("The agent refused the authentication code. The password or the protocol is wrong.") { IsDeviceRefusal = true },
			SnmpUsmFailure.DecryptionError => new DeviceAuthenticationException("The agent could not decrypt the request. The privacy password or protocol is wrong."),
			SnmpUsmFailure.UnknownEngineId => new DeviceProtocolException("The agent no longer knows its engine identifier."),
			_ => new DeviceProtocolException("The agent sent a report with a counter that is not of the security model."),
		};
		return refusal.Classified(failure);
	}

	private sealed record Reply(SnmpPdu Pdu, SnmpReport? Report, bool IsLocked);
}
