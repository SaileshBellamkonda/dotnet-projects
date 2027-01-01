// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>Tests of the answers of the agent double. Requests are built and answers read with <see cref="MiniBer"/>; the clauses are those of RFC 3416 section 4.2 and RFC 1157 section 4.1.</summary>
public sealed class SnmpAgentTableTests
{
	private const string DESCR = "1.3.6.1.2.1.1.1.0";

	private const string CONTACT = "1.3.6.1.2.1.1.4.0";

	private const string NAME = "1.3.6.1.2.1.1.5.0";

	private static SnmpAgentTable Table()
	{
		SnmpAgentTable table = new();
		table.Add(DESCR, MiniBer.OctetString("agent"u8), writable: false);
		table.Add(CONTACT, MiniBer.OctetString("operator"u8));
		return table;
	}

	private static byte[] Request(byte type, int version, int first, int second, params string[] oids) => MiniBer.Sequence(
		MiniBer.Integer(version),
		MiniBer.OctetString("public"u8),
		MiniBer.Constructed(type, MiniBer.Integer(7), MiniBer.Integer(first), MiniBer.Integer(second), MiniBer.Sequence([.. oids.Select(static oid => MiniBer.Sequence(MiniBer.Oid(oid), MiniBer.Null()))])));

	private static (long Status, long Index, List<(string Oid, byte Tag)> Bindings) Read(byte[]? response)
	{
		Assert.NotNull(response);
		MiniBer.Element pdu = MiniBer.Read(MiniBer.Read(response)[0].Content)[2];
		List<MiniBer.Element> fields = MiniBer.Read(pdu.Content);
		Assert.Equal(0xA2, pdu.Tag);
		Assert.Equal(7, MiniBer.ToInteger(fields[0].Content));
		return (MiniBer.ToInteger(fields[1].Content), MiniBer.ToInteger(fields[2].Content), [.. MiniBer.Read(fields[3].Content).Select(static binding =>
		{
			List<MiniBer.Element> parts = MiniBer.Read(binding.Content);
			return (MiniBer.ToOid(parts[0].Content), parts[1].Tag);
		})]);
	}

	[Fact]
	public void Get_OfKnownAndUnknownNames_GivesValuesAndExceptions()
	{
		SnmpAgentTable table = Table();
		table.NoSuchInstance(NAME);

		(long status, _, List<(string Oid, byte Tag)> bindings) = Read(table.Answer(Request(0xA0, 1, 0, 0, DESCR, NAME, "1.3.9")));

		Assert.Equal(0, status);
		Assert.Equal([(DESCR, (byte)0x04), (NAME, (byte)0x81), ("1.3.9", (byte)0x80)], bindings);
	}

	[Fact]
	public void Get_OfAnUnknownName_InVersion1_IsNoSuchName()
	{
		(long status, long index, _) = Read(Table().Answer(Request(0xA0, 0, 0, 0, DESCR, "1.3.9")));

		Assert.Equal((2, 2), (status, index));
	}

	[Fact]
	public void GetNext_WalksInOrder_AndEndsWithEndOfMibView()
	{
		SnmpAgentTable table = Table();

		Assert.Equal([(DESCR, (byte)0x04)], Read(table.Answer(Request(0xA1, 1, 0, 0, "1.3"))).Bindings);
		Assert.Equal([(CONTACT, (byte)0x82)], Read(table.Answer(Request(0xA1, 1, 0, 0, CONTACT))).Bindings);
	}

	[Fact]
	public void GetBulk_RepeatsUntilTheViewEnds()
	{
		(_, _, List<(string Oid, byte Tag)> bindings) = Read(Table().Answer(Request(0xA5, 1, 0, 5, "1.3")));

		Assert.Equal([(DESCR, (byte)0x04), (CONTACT, (byte)0x04), (CONTACT, (byte)0x82)], bindings);
	}

	[Fact]
	public void Set_ChangesAWritableVariable_AndRefusesAReadOnlyOne()
	{
		SnmpAgentTable table = Table();

		(long status, long index, _) = Read(table.Answer(Request(0xA3, 1, 0, 0, CONTACT, DESCR)));

		Assert.Equal((17, 2), (status, index));
		Assert.Equal([(CONTACT, (byte)0x04)], Read(table.Answer(Request(0xA0, 1, 0, 0, CONTACT))).Bindings);
		Assert.Equal(0, Read(table.Answer(Request(0xA3, 1, 0, 0, CONTACT))).Status);
		Assert.Equal([(CONTACT, (byte)0x05)], Read(table.Answer(Request(0xA0, 1, 0, 0, CONTACT))).Bindings);
	}

	[Fact]
	public void AResponseOverTheLimit_IsTooBig()
	{
		SnmpAgentTable table = Table();
		table.MaxResponseSize = 40;

		(long status, _, List<(string Oid, byte Tag)> bindings) = Read(table.Answer(Request(0xA0, 1, 0, 0, DESCR, CONTACT)));

		Assert.Equal(1, status);
		Assert.Empty(bindings);
	}

	[Fact]
	public void AnInjectedError_NamesItsBinding()
	{
		SnmpAgentTable table = Table();
		table.FailWith(CONTACT, 5);

		(long status, long index, _) = Read(table.Answer(Request(0xA0, 1, 0, 0, DESCR, CONTACT)));

		Assert.Equal((5, 2), (status, index));
	}

	[Fact]
	public void AWrongCommunity_OrGarbage_GetsNoAnswer()
	{
		Assert.Null(new SnmpAgentTable("private").Answer(Request(0xA0, 1, 0, 0, DESCR)));
		Assert.Null(Table().Answer(AgentFaults.Garbage));
	}
}
