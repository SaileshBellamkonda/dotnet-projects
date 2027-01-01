// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics;

using GoldBull.NetTiller.Protocol.Snmp.Codec;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>A version 3 message (RFC 3412 section 6). It carries either the scoped PDU or its encryption.</summary>
[DebuggerDisplay("SnmpV3Message {MessageId}")]
internal sealed class SnmpV3Message
{
	// What the version and security model fields hold (RFC 3412 section 6, RFC 3411 section 5).
	private const int WIRE_V3 = 3;

	private const int USM_MODEL = 3;

	// The smallest size every engine accepts (RFC 3412 section 6.3).
	private const int LEAST_MAX_SIZE = 484;

	public int MessageId { get; init; }

	public int MaxSize { get; init; }

	public SnmpMessageBits Bits { get; init; }

	public UsmSecurityParameters Security { get; init; } = new();

	public SnmpScopedPdu? ScopedPdu { get; init; }

	public ReadOnlyMemory<byte> EncryptedPdu { get; init; }

	/// <summary>Gets where the authentication parameters of a decoded message start in its datagram.</summary>
	/// <value>-1 when it has none, and on a message that was not decoded.</value>
	public int AuthOffset { get; private init; } = -1;

	/// <summary>Gets what the message reports.</summary>
	/// <value><see langword="null"/> unless the scoped PDU is in the clear and is a Report.</value>
	public SnmpReport? Report => ScopedPdu?.Pdu is { Type: SnmpPduType.Report, VarBinds: [SnmpVarBind first, ..] } ? new SnmpReport(first.Oid) : null;

	/// <summary>Builds the request that discovers an engine: no security, no user and no bindings (RFC 3414 section 4).</summary>
	public static SnmpV3Message Discovery(int messageId, int requestId, int maxSize) => new()
	{
		MessageId = messageId,
		MaxSize = maxSize,
		Bits = SnmpMessageBits.Reportable,
		ScopedPdu = new SnmpScopedPdu(default, default, new SnmpPdu(SnmpPduType.GetRequest, requestId, 0, 0, [])),
	};

	/// <summary>Lowers the limit of later sends to what the sender of this message accepts (RFC 3412 section 6.3).</summary>
	/// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
	public SnmpLimits LimitSends(SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(limits);

		return MaxSize < limits.MaxSendSize ? limits with { MaxSendSize = MaxSize } : limits;
	}

	/// <summary>Decodes a datagram. An encrypted scoped PDU stays encrypted.</summary>
	/// <remarks>The code of an authenticated message is not checked here. The bits that are not defined are ignored (RFC 3412 section 6.4).</remarks>
	/// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="SnmpDecodeException">The datagram is not a version 3 message of the user-based model within the limits.</exception>
	public static SnmpV3Message Decode(ReadOnlyMemory<byte> datagram, SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(limits);

		BerReader outer = new(datagram.Span, limits);
		BerReader message = outer.ReadConstructed(BerTag.SEQUENCE);
		outer.EnsureEnd();

		if (message.ReadInteger32() != WIRE_V3)
		{
			throw new SnmpDecodeException("The version is not 3.", message.Offset);
		}

		BerReader header = message.ReadConstructed(BerTag.SEQUENCE);
		int messageId = header.ReadInteger32();
		int maxSize = header.ReadInteger32();
		ReadOnlySpan<byte> flags = header.ReadOctets();
		int model = header.ReadInteger32();
		header.EnsureEnd();
		if (messageId < 0 || maxSize < LEAST_MAX_SIZE || flags.Length != 1 || model != USM_MODEL)
		{
			throw new SnmpDecodeException("The header is out of range or of another security model.", header.Offset);
		}

		SnmpMessageBits bits = (SnmpMessageBits)flags[0] & (SnmpMessageBits.Authenticated | SnmpMessageBits.Private | SnmpMessageBits.Reportable);
		if (IsPrivacyAlone(bits))
		{
			throw new SnmpDecodeException("The message has privacy without authentication.", header.Offset);
		}

		BerReader wrapper = message.ReadEncapsulated();
		UsmSecurityParameters security = UsmSecurityParameters.Read(ref wrapper, out int authOffset);
		wrapper.EnsureEnd();

		bool isPrivate = bits.HasFlag(SnmpMessageBits.Private);
		byte[] encrypted = isPrivate ? message.ReadOctets().ToArray() : [];
		SnmpScopedPdu? scoped = isPrivate ? null : SnmpScopedPdu.Read(ref message, limits);
		message.EnsureEnd();

		return new SnmpV3Message
		{
			MessageId = messageId,
			MaxSize = maxSize,
			Bits = bits,
			Security = security,
			ScopedPdu = scoped,
			EncryptedPdu = encrypted,
			AuthOffset = authOffset,
		};
	}

	/// <summary>Encodes the message and tells where the authentication parameters start, or -1 when it has none.</summary>
	/// <remarks>The parameters are written as they are given. For a code, give zeros of its length and patch them in the result.</remarks>
	/// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The message is not well formed, or it is over a limit.</exception>
	public byte[] Encode(SnmpLimits limits, out int authOffset)
	{
		ArgumentNullException.ThrowIfNull(limits);

		bool isPrivate = Bits.HasFlag(SnmpMessageBits.Private);
		if (MessageId < 0 || MaxSize < LEAST_MAX_SIZE || IsPrivacyAlone(Bits) || isPrivate != (ScopedPdu is null) || isPrivate == EncryptedPdu.IsEmpty)
		{
			throw new ArgumentException("The message is not well formed.");
		}

		ArrayBufferWriter<byte> output = new();
		BerWriter writer = new(output, limits);
		writer.BeginConstructed(BerTag.SEQUENCE);
		writer.WriteInteger32(WIRE_V3);
		writer.BeginConstructed(BerTag.SEQUENCE);
		writer.WriteInteger32(MessageId);
		writer.WriteInteger32(MaxSize);
		writer.WriteOctets([(byte)Bits]);
		writer.WriteInteger32(USM_MODEL);
		writer.EndConstructed();

		// An octet string that holds a sequence has its length set the way a constructed element does.
		writer.BeginConstructed(BerTag.OCTET_STRING);
		Security.Write(writer);
		writer.EndConstructed();
		if (ScopedPdu is null)
		{
			writer.WriteOctets(EncryptedPdu.Span);
		}
		else
		{
			ScopedPdu.Write(writer, limits);
		}

		writer.EndConstructed();
		writer.Complete();
		authOffset = Security.AuthParameters.IsEmpty ? -1 : writer.Mark;
		return output.WrittenSpan.ToArray();
	}

	private static bool IsPrivacyAlone(SnmpMessageBits bits) => (bits & (SnmpMessageBits.Authenticated | SnmpMessageBits.Private)) == SnmpMessageBits.Private;
}
