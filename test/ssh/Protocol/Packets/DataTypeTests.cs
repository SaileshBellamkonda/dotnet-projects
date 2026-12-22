// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Packets;

/// <summary>The data types of RFC 4251 section 5.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class DataTypeTests
{
	[Fact]
	[Trait("Case", "TC-TRANSPORT-001")]
	public void Boolean_ReadsAnyNonZeroAsTrue_AndWritesZeroOrOne()
	{
		SshDataReader reader = new([0x00, 0x01, 0x02, 0xff]);

		Assert.False(reader.ReadBoolean());
		Assert.True(reader.ReadBoolean());
		Assert.True(reader.ReadBoolean());
		Assert.True(reader.ReadBoolean());

		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteBoolean(false);
		writer.WriteBoolean(true);

		Assert.Equal([0x00, 0x01], output.WrittenSpan.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-002")]
	public void Integers_AreBigEndian()
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteUInt32(0x01020304);
		writer.WriteUInt64(0x0102030405060708);

		Assert.Equal([1, 2, 3, 4, 1, 2, 3, 4, 5, 6, 7, 8], output.WrittenSpan.ToArray());

		SshDataReader reader = new(output.WrittenSpan);

		Assert.Equal(0x01020304u, reader.ReadUInt32());
		Assert.Equal(0x0102030405060708ul, reader.ReadUInt64());
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-003")]
	public void Strings_CarryArbitraryBytes()
	{
		byte[] all = [.. Enumerable.Range(0, 256).Select(static value => (byte)value)];

		foreach (byte[] value in (byte[][])[all, [1, 0, 2], []])
		{
			ArrayBufferWriter<byte> output = new();
			new SshDataWriter(output).WriteString(value);

			Assert.Equal(value.Length + 4, output.WrittenCount);
			Assert.Equal([0, 0, (byte)(value.Length >> 8), (byte)value.Length], output.WrittenSpan[..4].ToArray());

			SshDataReader reader = new(output.WrittenSpan);

			Assert.Equal(value, reader.ReadString().ToArray());
		}
	}

	[Theory]
	[InlineData(0xffffffffu)]
	[InlineData(5u)]
	[Trait("Case", "TC-TRANSPORT-004")]
	public void String_LongerThanTheData_IsRejectedWithoutAllocating(uint length)
	{
		byte[] data = new PeerDataWriter().WriteUInt32(length).WriteRaw("abcd"u8).ToArray();
		long before = GC.GetAllocatedBytesForCurrentThread();

		SshException exception = Assert.Throws<SshException>(() =>
		{
			SshDataReader reader = new(data);
			reader.ReadString();
		});

		Assert.Equal(SshDisconnectReason.ProtocolError, exception.DisconnectReason);
		Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 1024 * 1024);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-005")]
	public void Text_IsUtf8_AndNamesAreUsAscii()
	{
		const string TEXT = "Verbindung geschlossen: grün, é, 漢";
		ArrayBufferWriter<byte> output = new();
		new SshDataWriter(output).WriteString(TEXT);
		SshDataReader reader = new(output.WrittenSpan);

		Assert.Equal(TEXT, reader.ReadText());

		byte[] name = new PeerDataWriter().WriteString([(byte)'a', 0x80]).ToArray();
		SshException exception = Assert.Throws<SshException>(() =>
		{
			SshDataReader bad = new(name);
			bad.ReadName();
		});

		Assert.Equal(SshDisconnectReason.ProtocolError, exception.DisconnectReason);
	}

	[Theory]
	[InlineData("1", "0000000101")]
	[InlineData("255", "0000000200FF")]
	[InlineData("305441741", "000000041234ABCD")]
	[Trait("Case", "TC-TRANSPORT-006")]
	public void Mpint_OfAPositiveValue_HasNoRedundantByte(string value, string expected) => AssertMpint(value, expected);

	[Theory]
	[InlineData("-1", "00000001FF")]
	[InlineData("-129", "00000002FF7F")]
	[InlineData("-256", "00000002FF00")]
	[Trait("Case", "TC-TRANSPORT-007")]
	public void Mpint_OfANegativeValue_IsTwosComplement(string value, string expected) => AssertMpint(value, expected);

	[Fact]
	[Trait("Case", "TC-TRANSPORT-008")]
	public void Mpint_Zero_IsEmpty_AndRedundantBytesAreRejected()
	{
		AssertMpint("0", "00000000");

		foreach (string redundant in (string[])["000000020001", "00000002FFFF"])
		{
			byte[] data = Convert.FromHexString(redundant);
			SshException exception = Assert.Throws<SshException>(() =>
			{
				SshDataReader reader = new(data);
				reader.ReadMpint();
			});

			Assert.Equal(SshDisconnectReason.ProtocolError, exception.DisconnectReason);
		}
	}

	[Theory]
	[InlineData(new string[0], "00000000")]
	[InlineData(new[] { "zlib" }, "000000047A6C6962")]
	[InlineData(new[] { "zlib", "none" }, "000000097A6C69622C6E6F6E65")]
	[Trait("Case", "TC-TRANSPORT-009")]
	public void NameList_KeepsItsOrder(string[] names, string expected)
	{
		ArrayBufferWriter<byte> output = new();
		new SshDataWriter(output).WriteNameList(names);

		Assert.Equal(expected, Convert.ToHexString(output.WrittenSpan));

		SshDataReader reader = new(output.WrittenSpan);

		Assert.Equal(names, reader.ReadNameList());
	}

	private static void AssertMpint(string value, string expected)
	{
		BigInteger number = BigInteger.Parse(value, CultureInfo.InvariantCulture);
		ArrayBufferWriter<byte> output = new();
		new SshDataWriter(output).WriteMpint(number);

		Assert.Equal(expected, Convert.ToHexString(output.WrittenSpan));

		SshDataReader reader = new(output.WrittenSpan);

		Assert.Equal(number, reader.ReadMpint());
	}
}
