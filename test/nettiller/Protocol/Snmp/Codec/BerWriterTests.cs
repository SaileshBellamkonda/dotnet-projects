// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Tests of the writer against the vectors.</summary>
public sealed class BerWriterTests
{
	private static byte[] Written(Action<BerWriter> write, SnmpLimits? limits = null)
	{
		ArrayBufferWriter<byte> output = new();
		BerWriter writer = new(output, limits ?? new SnmpLimits());
		write(writer);
		writer.Complete();
		return output.WrittenSpan.ToArray();
	}

	// V20.
	[Theory]
	[InlineData(0, "020100")]
	[InlineData(128, "02020080")]
	[InlineData(-129, "0202ff7f")]
	[InlineData(int.MinValue, "020480000000")]
	public void WriteInteger32_IsMinimal(int number, string octets) => Assert.Equal(Vectors.Hex(octets), Written(writer => writer.WriteInteger32(number)));

	// V21.
	[Theory]
	[InlineData(4_294_967_295UL, 0x41, "410500ffffffff")]
	[InlineData(ulong.MaxValue, 0x46, "460900ffffffffffffffff")]
	public void WriteUnsigned_KeepsTheLeadingZero(ulong number, byte tag, string octets) => Assert.Equal(Vectors.Hex(octets), Written(writer => writer.WriteUnsigned(number, tag)));

	// V22.
	[Theory]
	[InlineData("1.3", "06012b")]
	[InlineData("1.3.16384", "06042b818000")]
	[InlineData("2.999", "06028837")]
	public void WriteObjectIdentifier_MatchesTheVectors(string dotted, string octets) =>
		Assert.Equal(Vectors.Hex(octets), Written(writer => writer.WriteObjectIdentifier(new SnmpOid(dotted))));

	// V23: the shortest length form, checked on the header of an octet string.
	[Theory]
	[InlineData(127, "047f")]
	[InlineData(128, "048180")]
	[InlineData(256, "04820100")]
	public void WriteOctets_UsesTheShortestLength(int length, string header) =>
		Assert.Equal([.. Vectors.Hex(header), .. new byte[length]], Written(writer => writer.WriteOctets(new byte[length])));

	[Fact]
	public void Write_OverTheSendLimit_IsRefused() =>
		Assert.Throws<ArgumentException>(static () => Written(static writer => writer.WriteOctets(new byte[8]), new SnmpLimits { MaxSendSize = 9 }));

	// RFC 2578 section 3.5.
	[Theory]
	[InlineData("1")]
	[InlineData("3.1")]
	[InlineData("1.40")]
	[InlineData("1.3.4294967296")]
	[InlineData("1.3..6")]
	public void WriteObjectIdentifier_RefusesWhatCannotBeEncoded(string dotted) =>
		Assert.Throws<ArgumentException>(() => Written(writer => writer.WriteObjectIdentifier(new SnmpOid(dotted))));

	// A length that grows when the element is closed moves the contents up.
	[Fact]
	public void Constructed_WithALongForm_KeepsItsContents() =>
		Assert.Equal(
			[.. Vectors.Hex("3081 83 048180"), .. new byte[128]],
			Written(static writer =>
			{
				writer.BeginConstructed(0x30);
				writer.WriteOctets(new byte[128]);
				writer.EndConstructed();
			}));

	[Fact]
	public void Constructed_CarriesTheLengthOfItsContents() =>
		Assert.Equal(
			Vectors.Hex("3005 020101 0500"),
			Written(static writer =>
			{
				writer.BeginConstructed(0x30);
				writer.WriteInteger32(1);
				writer.WriteNull();
				writer.EndConstructed();
			}));
}
