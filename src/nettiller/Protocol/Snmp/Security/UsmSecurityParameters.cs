// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.NetTiller.Protocol.Snmp.Codec;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>The security parameters of the model (RFC 3414 section 2.4), which travel as an octet string that holds a sequence.</summary>
internal sealed record UsmSecurityParameters
{
	// RFC 3414 section 2.4 and RFC 3411 section 5; the code of RFC 7860 is at most 48 octets and the salt of section 8.1.1.1 is 8.
	private const int MAX_ENGINE_ID = 32;

	private const int MAX_USER_NAME = 32;

	private const int MAX_AUTH = 48;

	private const int MAX_PRIVACY = 8;

	public ReadOnlyMemory<byte> EngineId { get; init; }

	public int EngineBoots { get; init; }

	public int EngineTime { get; init; }

	public ReadOnlyMemory<byte> UserName { get; init; }

	public ReadOnlyMemory<byte> AuthParameters { get; init; }

	public ReadOnlyMemory<byte> PrivacyParameters { get; init; }

	/// <summary>Encodes the sequence, without the octet string around it.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A field is over its bound.</exception>
	public byte[] Encode(SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(limits);

		ArrayBufferWriter<byte> output = new();
		BerWriter writer = new(output, limits);
		Write(writer);
		writer.Complete();
		return output.WrittenSpan.ToArray();
	}

	/// <summary>Decodes the sequence.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="SnmpDecodeException">The data is not the security parameters within the bounds.</exception>
	public static UsmSecurityParameters Decode(ReadOnlyMemory<byte> data, SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(limits);

		BerReader reader = new(data.Span, limits);
		UsmSecurityParameters parameters = Read(ref reader, out _);
		reader.EnsureEnd();
		return parameters;
	}

	/// <summary>Writes the sequence, marking the authentication parameters.</summary>
	internal void Write(BerWriter writer)
	{
		if (EngineId.Length > MAX_ENGINE_ID || UserName.Length > MAX_USER_NAME || AuthParameters.Length > MAX_AUTH || PrivacyParameters.Length > MAX_PRIVACY
			|| EngineBoots < 0 || EngineTime < 0)
		{
			throw new ArgumentException("A security parameter is out of its bounds.");
		}

		writer.BeginConstructed(BerTag.SEQUENCE);
		writer.WriteOctets(EngineId.Span);
		writer.WriteInteger32(EngineBoots);
		writer.WriteInteger32(EngineTime);
		writer.WriteOctets(UserName.Span);
		writer.WriteMarkedOctets(AuthParameters.Span);
		writer.WriteOctets(PrivacyParameters.Span);
		writer.EndConstructed();
	}

	/// <summary>Takes the sequence and tells where the authentication parameters start, or -1 when they are empty.</summary>
	internal static UsmSecurityParameters Read(ref BerReader reader, out int authOffset)
	{
		BerReader sequence = reader.ReadConstructed(BerTag.SEQUENCE);
		ReadOnlySpan<byte> engineId = ReadBounded(ref sequence, MAX_ENGINE_ID);
		int boots = ReadCount(ref sequence);
		int time = ReadCount(ref sequence);
		ReadOnlySpan<byte> userName = ReadBounded(ref sequence, MAX_USER_NAME);
		ReadOnlySpan<byte> auth = ReadBounded(ref sequence, MAX_AUTH);
		authOffset = auth.IsEmpty ? -1 : sequence.Offset - auth.Length;
		ReadOnlySpan<byte> privacy = ReadBounded(ref sequence, MAX_PRIVACY);
		sequence.EnsureEnd();

		return new UsmSecurityParameters
		{
			EngineId = engineId.ToArray(),
			EngineBoots = boots,
			EngineTime = time,
			UserName = userName.ToArray(),
			AuthParameters = auth.ToArray(),
			PrivacyParameters = privacy.ToArray(),
		};
	}

	private static ReadOnlySpan<byte> ReadBounded(ref BerReader reader, int most)
	{
		ReadOnlySpan<byte> octets = reader.ReadOctets();
		return octets.Length <= most ? octets : throw new SnmpDecodeException("A security parameter is longer than its bound.", reader.Offset);
	}

	private static int ReadCount(ref BerReader reader)
	{
		int number = reader.ReadInteger32();
		return number >= 0 ? number : throw new SnmpDecodeException("The engine boots or time is negative.", reader.Offset);
	}
}
