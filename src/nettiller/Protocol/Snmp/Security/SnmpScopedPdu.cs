// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

using GoldBull.NetTiller.Protocol.Snmp.Codec;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>A PDU and the context it belongs to (RFC 3412 section 6.8).</summary>
/// <param name="ContextEngineId">The context engine identifier.</param>
/// <param name="ContextName">The context name.</param>
/// <param name="Pdu">The PDU.</param>
internal sealed record SnmpScopedPdu(ReadOnlyMemory<byte> ContextEngineId, ReadOnlyMemory<byte> ContextName, SnmpPdu Pdu)
{
	// The longest SnmpAdminString (RFC 3411 section 5), which a context name is.
	private const int MAX_CONTEXT_NAME = 255;

	// A cipher of 8-octet blocks adds at most this much.
	private const int MAX_PADDING = 7;

	/// <summary>Encodes the scoped PDU, which is what privacy encrypts.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The PDU is not one version 3 has, or a limit is passed.</exception>
	public byte[] Encode(SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(limits);

		ArrayBufferWriter<byte> output = new();
		BerWriter writer = new(output, limits);
		Write(writer, limits);
		writer.Complete();
		return output.WrittenSpan.ToArray();
	}

	/// <summary>Decodes a decrypted scoped PDU. Up to 7 octets after it are the padding of the cipher and are ignored (RFC 3414 section 8.1.1.2).</summary>
	/// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="SnmpDecodeException">The data does not start with a scoped PDU within the limits.</exception>
	public static SnmpScopedPdu Decode(ReadOnlyMemory<byte> data, SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(limits);

		BerReader reader = new(data.Span, limits);
		SnmpScopedPdu scoped = Read(ref reader, limits);
		return data.Length - reader.Offset <= MAX_PADDING ? scoped : throw new SnmpDecodeException("More than padding follows the scoped PDU.", reader.Offset);
	}

	/// <summary>Encrypts the scoped PDU and clears the plain encoding.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="privacy"/> or <paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The PDU is not one version 3 has, or a limit is passed.</exception>
	public byte[] Encrypt(IUsmPrivacy privacy, ReadOnlySpan<byte> localizedKey, int boots, int time, ReadOnlySpan<byte> salt, SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(privacy);
		ArgumentNullException.ThrowIfNull(limits);

		ArrayBufferWriter<byte> output = new();
		BerWriter writer = new(output, limits);
		try
		{
			Write(writer, limits);
			writer.Complete();
			return privacy.Encrypt(localizedKey, boots, time, salt, output.WrittenSpan);
		}
		finally
		{
			writer.Erase();
			output.Clear();
		}
	}

	/// <summary>Decrypts the scoped PDU of a message, whose code the caller has verified.</summary>
	/// <remarks>Every way of failing gives the same message, as a wrong key shows only as data that does not decode.</remarks>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="SnmpDecodeException">The data does not decrypt to a scoped PDU.</exception>
	public static SnmpScopedPdu Decrypt(IUsmPrivacy privacy, ReadOnlySpan<byte> localizedKey, SnmpV3Message message, SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(privacy);
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(limits);

		byte[] plaintext = [];
		try
		{
			UsmSecurityParameters security = message.Security;
			plaintext = privacy.Decrypt(localizedKey, security.EngineBoots, security.EngineTime, security.PrivacyParameters.Span, message.EncryptedPdu.Span);
			return Decode(plaintext, limits);
		}
		catch (SnmpDecodeException)
		{
			throw new SnmpDecodeException("The data does not decrypt to a scoped PDU.", 0);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(plaintext);
		}
	}

	/// <summary>Writes the scoped PDU.</summary>
	internal void Write(BerWriter writer, SnmpLimits limits)
	{
		if (ContextName.Length > MAX_CONTEXT_NAME)
		{
			throw new ArgumentException("The context name is longer than its bound.");
		}

		writer.BeginConstructed(BerTag.SEQUENCE);
		writer.WriteOctets(ContextEngineId.Span);
		writer.WriteOctets(ContextName.Span);
		SnmpPduCodec.Write(writer, Pdu, SnmpVersion.V3, limits);
		writer.EndConstructed();
	}

	/// <summary>Takes a scoped PDU.</summary>
	internal static SnmpScopedPdu Read(ref BerReader reader, SnmpLimits limits)
	{
		BerReader sequence = reader.ReadConstructed(BerTag.SEQUENCE);
		byte[] engineId = sequence.ReadOctets().ToArray();
		ReadOnlySpan<byte> name = sequence.ReadOctets();
		if (name.Length > MAX_CONTEXT_NAME)
		{
			throw new SnmpDecodeException("The context name is longer than its bound.", sequence.Offset);
		}

		byte[] contextName = name.ToArray();
		SnmpPdu pdu = SnmpPduCodec.Read(ref sequence, SnmpVersion.V3, limits);
		sequence.EnsureEnd();

		// A Report names its error counter in a binding (RFC 3412 section 7.1 step 3).
		return pdu.Type == SnmpPduType.Report && pdu.VarBinds.Count == 0
			? throw new SnmpDecodeException("A Report has no binding.", sequence.Offset)
			: new SnmpScopedPdu(engineId, contextName, pdu);
	}
}
