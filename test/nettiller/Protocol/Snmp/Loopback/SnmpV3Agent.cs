// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>
/// The authoritative engine of SNMPv3 with the user-based security model: it checks each request in the order of RFC 3414 section 3.2, answers a failed check with a report, and answers the others from a
/// <see cref="SnmpAgentTable"/> at the security level of the request. It shares no code with the package.
/// </summary>
/// <remarks>
/// <para>
/// Give <see cref="Answer"/> to a <see cref="LoopbackSnmpAgent"/> as its responder. A report is sent only for a request with the reportable flag. An unauthenticated report carries boots 0 and time 0, so
/// that a manager learns the time only from the authenticated report of <see cref="AgentReport.NotInTimeWindow"/> (RFC 3414 section 4).
/// </para>
/// <para>A message that does not parse, is longer than <see cref="MaxMessageSize"/>, or names another context gets no answer.</para>
/// </remarks>
/// <param name="variables">The variables the agent serves.</param>
/// <param name="timeProvider">The clock of the engine time.</param>
/// <param name="engineId">The engine identifier; <see langword="null"/> for a fixed one.</param>
internal sealed class SnmpV3Agent(SnmpAgentTable variables, TimeProvider timeProvider, byte[]? engineId = null)
{
	private const int TIME_WINDOW = 150;

	private readonly Lock _state = new();

	private readonly byte[] _engineId = engineId ?? [0x80, 0x00, 0x00, 0x00, 0x05, 0x01, 0x02, 0x03, 0x04];

	private readonly Dictionary<string, User> _users = new(StringComparer.Ordinal);

	private readonly Dictionary<AgentReport, uint> _counters = [];

	private long _booted = timeProvider.GetTimestamp();

	private ulong _salt = 0x1122_3344_5566_7788;

	private AgentReport? _rejectNext;

	private bool _tamperNext;

	/// <summary>Gets the engine identifier.</summary>
	public ReadOnlyMemory<byte> EngineId => _engineId;

	/// <summary>Gets or sets <c>snmpEngineBoots</c>.</summary>
	public int Boots { get; set; } = 1;

	/// <summary>Gets <c>snmpEngineTime</c>: the whole seconds since the last boot.</summary>
	public int EngineTime => (int)timeProvider.GetElapsedTime(_booted).TotalSeconds;

	/// <summary>Gets the name of the context the variables are in.</summary>
	public string ContextName { get; init; } = string.Empty;

	/// <summary>Gets or sets the largest message the agent accepts, which it announces in <c>msgMaxSize</c>.</summary>
	public int MaxMessageSize { get; set; } = 65_507;

	/// <summary>Adds or replaces a user and derives its keys for this engine.</summary>
	/// <param name="name">The user name.</param>
	/// <param name="authProtocol">The authentication protocol.</param>
	/// <param name="authPassword">The authentication password, unused without authentication.</param>
	/// <param name="privProtocol">The privacy protocol; none without authentication.</param>
	/// <param name="privPassword">The privacy password, unused without privacy.</param>
	public void AddUser(
		string name,
		AgentAuthProtocol authProtocol = AgentAuthProtocol.None,
		string authPassword = "",
		AgentPrivProtocol privProtocol = AgentPrivProtocol.None,
		string privPassword = "")
	{
		byte[]? authKey = authProtocol == AgentAuthProtocol.None ? null : AgentUsmCrypto.Localize(authProtocol, authPassword, _engineId);

		// RFC 3826 section 1.2: the privacy password is localized with the authentication hash, and 16 octets are used.
		byte[]? privKey = privProtocol == AgentPrivProtocol.None ? null : AgentUsmCrypto.Localize(authProtocol, privPassword, _engineId)[..16];
		lock (_state)
		{
			_users[name] = new User(authProtocol, authKey, privProtocol, privKey);
		}
	}

	/// <summary>Restarts the engine: one more boot, and the time at zero.</summary>
	public void Reboot()
	{
		lock (_state)
		{
			Boots = Boots == int.MaxValue ? Boots : Boots + 1;
			_booted = timeProvider.GetTimestamp();
		}
	}

	/// <summary>Answers the next request that passes identification, authentication and the time window with a report instead.</summary>
	/// <param name="report">The counter of the report; <see cref="AgentReport.NotInTimeWindow"/> is authenticated when the request is.</param>
	public void RejectNext(AgentReport report)
	{
		lock (_state)
		{
			_rejectNext = report;
		}
	}

	/// <summary>Changes the last octet of the next reply, after it was authenticated.</summary>
	public void TamperNext()
	{
		lock (_state)
		{
			_tamperNext = true;
		}
	}

	/// <summary>Builds the answer to a datagram.</summary>
	/// <param name="datagram">The datagram.</param>
	/// <returns>The response or report, or <see langword="null"/> for no answer.</returns>
	public byte[]? Answer(ReadOnlyMemory<byte> datagram)
	{
		lock (_state)
		{
			try
			{
				byte[]? reply = datagram.Length <= MaxMessageSize ? Respond(datagram.Span) : null;
				if (reply is not null && _tamperNext)
				{
					_tamperNext = false;
					reply[^1] ^= 0x01;
				}

				return reply;
			}
			catch (Exception exception) when (exception is FormatException or ArgumentException or IndexOutOfRangeException or OverflowException)
			{
				return null;
			}
		}
	}

	private byte[]? Respond(ReadOnlySpan<byte> datagram)
	{
		AgentV3Message request = AgentV3Message.Read(datagram);
		bool authenticated = (request.Flags & AgentV3Message.AUTH) != 0;
		bool encrypted = (request.Flags & AgentV3Message.PRIV) != 0;

		if (!request.EngineId.AsSpan().SequenceEqual(_engineId))
		{
			return Report(request, AgentReport.UnknownEngineId);
		}

		if (!_users.TryGetValue(Encoding.UTF8.GetString(request.UserName), out User? user))
		{
			return Report(request, AgentReport.UnknownUserName);
		}

		if ((authenticated && user.AuthKey is null) || (encrypted && user.PrivKey is null))
		{
			return Report(request, AgentReport.UnsupportedSecurityLevel);
		}

		if (authenticated && !IsAuthentic(datagram, request, user))
		{
			return Report(request, AgentReport.WrongDigest);
		}

		User? signer = authenticated ? user : null;
		if (authenticated && (Boots == int.MaxValue || request.Boots != Boots || Math.Abs(request.Time - EngineTime) > TIME_WINDOW))
		{
			return Report(request, AgentReport.NotInTimeWindow, signer);
		}

		if (_rejectNext is { } rejection)
		{
			_rejectNext = null;
			return Report(request, rejection, rejection == AgentReport.NotInTimeWindow ? signer : null);
		}

		byte[] scoped = request.Data;
		int padding = 0;
		if (encrypted)
		{
			List<MiniBer.Element> data = MiniBer.Read(request.Data);
			bool des = user.PrivProtocol == AgentPrivProtocol.Des;
			if (data is not [{ Tag: 0x04 }] || request.Salt.Length != 8 || (des && data[0].Content.Length % 8 != 0))
			{
				return Report(request, AgentReport.DecryptionError);
			}

			scoped = AgentUsmCrypto.Crypt(user.PrivProtocol, user.PrivKey!, request.Boots, request.Time, request.Salt, data[0].Content, encrypt: false); // level checked above
			padding = des ? 7 : 0;
		}

		(byte[] contextEngineId, byte[] contextName, byte[] pdu) = AgentV3Message.ReadScopedPdu(scoped, padding);
		if (!contextEngineId.AsSpan().SequenceEqual(_engineId) || !contextName.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(ContextName)))
		{
			return null;
		}

		byte[]? response = variables.AnswerPdu(pdu);
		return response is null ? null : Secure(request, signer, encrypted, AgentV3Message.ScopedPdu(_engineId, contextName, response));
	}

	private static bool IsAuthentic(ReadOnlySpan<byte> datagram, AgentV3Message request, User user)
	{
		if (request.Mac.Length != AgentUsmCrypto.MacLength(user.AuthProtocol))
		{
			return false;
		}

		// RFC 3414 section 6.3.2: over the octets as received, with the parameters zeroed.
		byte[] zeroed = datagram.ToArray();
		zeroed.AsSpan(request.MacOffset, request.Mac.Length).Clear();
		return CryptographicOperations.FixedTimeEquals(AgentUsmCrypto.Mac(user.AuthProtocol, user.AuthKey!, zeroed), request.Mac); // level checked by the caller
	}

	// RFC 3416 section 4: a report has no error and one variable; the request identifier is 0 when it cannot be read.
	private byte[]? Report(AgentV3Message request, AgentReport report, User? signer = null)
	{
		if ((request.Flags & AgentV3Message.REPORTABLE) == 0)
		{
			return null;
		}

		long requestId = 0;
		if ((request.Flags & AgentV3Message.PRIV) == 0)
		{
			byte[] pdu = AgentV3Message.ReadScopedPdu(request.Data).Pdu;
			requestId = MiniBer.ToInteger(MiniBer.Read(MiniBer.Read(pdu)[0].Content)[0].Content);
		}

		uint count = _counters.GetValueOrDefault(report) + 1;
		_counters[report] = count;
		byte[] binding = MiniBer.Sequence(MiniBer.Oid($"1.3.6.1.6.3.15.1.1.{(int)report}.0"), MiniBer.Unsigned(count, 0x41));
		byte[] body = MiniBer.Constructed(0xA8, MiniBer.Integer(requestId), MiniBer.Integer(0), MiniBer.Integer(0), MiniBer.Sequence(binding));
		return Secure(request, signer, encrypt: false, AgentV3Message.ScopedPdu(_engineId, [], body));
	}

	// Builds the message of a reply: encrypted first, then authenticated (RFC 3414 section 3.1).
	private byte[] Secure(AgentV3Message request, User? signer, bool encrypt, byte[] scoped)
	{
		int boots = signer is null ? 0 : Boots;
		int time = signer is null ? 0 : EngineTime;
		byte[] salt = [];
		byte[] data = scoped;
		if (encrypt && signer is not null)
		{
			salt = NextSalt(signer.PrivProtocol, boots);
			data = MiniBer.OctetString(AgentUsmCrypto.Crypt(signer.PrivProtocol, signer.PrivKey!, boots, time, salt, scoped, encrypt: true)); // level checked by the caller
		}

		AgentV3Message reply = new()
		{
			MessageId = request.MessageId,
			MaxSize = MaxMessageSize,
			Flags = (byte)((signer is null ? 0 : AgentV3Message.AUTH) | (encrypt ? AgentV3Message.PRIV : 0)),
			EngineId = _engineId,
			Boots = boots,
			Time = time,
			UserName = request.UserName,
			Mac = signer is null ? [] : new byte[AgentUsmCrypto.MacLength(signer.AuthProtocol)],
			Salt = salt,
			Data = data,
		};

		byte[] message = reply.Encode();
		return signer is null ? message : (reply with { Mac = AgentUsmCrypto.Mac(signer.AuthProtocol, signer.AuthKey!, message) }).Encode(); // a signer has a key
	}

	// DES: the boots and a counter (RFC 3414 section 8.1.1.1); AES: a 64-bit counter (RFC 3826 section 3.1.2.1).
	private byte[] NextSalt(AgentPrivProtocol protocol, int boots)
	{
		ulong number = ++_salt;
		if (protocol == AgentPrivProtocol.Des)
		{
			number = ((ulong)(uint)boots << 32) | (uint)number;
		}

		byte[] salt = new byte[sizeof(ulong)];
		System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(salt, number);
		return salt;
	}

	private sealed record User(AgentAuthProtocol AuthProtocol, byte[]? AuthKey, AgentPrivProtocol PrivProtocol, byte[]? PrivKey);
}
