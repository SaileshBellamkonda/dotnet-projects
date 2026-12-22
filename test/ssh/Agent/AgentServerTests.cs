// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Agent.Doubles;

namespace GoldBull.Ssh.Agent;

/// <summary>Listing and adding keys, on the wire (RFC 9987 sections 5.2 and 5.5).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed partial class AgentServerTests : IDisposable
{
	private const byte LIFETIME = 1;
	private const byte CONFIRM = 2;
	private const byte CONSTRAINT_EXTENSION = 255;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AgentServerTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-AGENT-001")]
	public async Task List_OfAnEmptyAgent_HoldsNoKey()
	{
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		Assert.Empty(await ListAsync(client));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-002")]
	public async Task List_HoldsEachKeyAndItsComment()
	{
		WireKey rsa = WireKey.Rsa;
		WireKey ecdsa = WireKey.Ecdsa();
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, rsa, "first");
		await AddAsync(client, ecdsa, "second");

		IReadOnlyList<(byte[] Blob, string Comment)> keys = await ListAsync(client);

		Assert.Equal(2, keys.Count);
		Assert.Equal("first", Assert.Single(keys, key => key.Blob.SequenceEqual(rsa.Blob)).Comment);
		Assert.Equal("second", Assert.Single(keys, key => key.Blob.SequenceEqual(ecdsa.Blob)).Comment);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-003")]
	public async Task Add_AnRsaKey_ListsThePublicKeyOfItsIntegers()
	{
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		await AddAsync(client, WireKey.Rsa, "rsa");

		Assert.Equal(WireKey.Rsa.Blob, Assert.Single(await ListAsync(client)).Blob);
	}

	[Theory]
	[InlineData(256)]
	[InlineData(384)]
	[InlineData(521)]
	[Trait("Case", "TC-AGENT-004")]
	public async Task Add_AnEcdsaKey_SignsVerifiably(int bits)
	{
		WireKey key = WireKey.Ecdsa(bits);
		byte[] data = RandomNumberGenerator.GetBytes(64);
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		await AddAsync(client, key, "ecdsa");

		key.Verify(await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign(data)), data);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-005")]
	public async Task Add_ADsaKeyWithoutTheLegacyAlgorithms_Fails()
	{
		WireKey key = WireKey.Dsa();
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		AgentMessage reply = await client.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, key.Add("dsa"));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Empty(await ListAsync(client));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-007")]
	public async Task Add_AnUnknownKeyType_Fails_AndTheConnectionGoesOn()
	{
		PeerDataWriter add = new PeerDataWriter()
			.WriteString("ssh-ed25519")
			.WriteString(RandomNumberGenerator.GetBytes(32))
			.WriteString(RandomNumberGenerator.GetBytes(64))
			.WriteString("ed25519");
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		AgentMessage reply = await client.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, add);

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Empty(await ListAsync(client));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-008")]
	public async Task Add_APluggedInKeyType_IsParsedListedAndUsedByIt()
	{
		PluginKeyType type = new();
		await using AgentHarness agent = new(algorithms: builder => builder.AddKeyType(AgentHarness.OWNER, type));
		await using AgentWire client = agent.OpenWire();

		Assert.Equal(AgentNumbers.SUCCESS, (await client.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, PluginKeyType.Add("secret", "mine"))).Type);

		Assert.Equal(PluginKeyType.Blob("secret"), Assert.Single(await ListAsync(client)).Blob);
		AgentMessage signed = await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, SignRequest(PluginKeyType.Blob("secret")));
		Assert.Equal(AgentNumbers.SIGN_RESPONSE, signed.Type);
		PeerDataReader signature = new(new PeerDataReader(signed.Contents).ReadString());
		Assert.Equal(PluginKeyType.NAME, signature.ReadText());
		Assert.Equal("terces", signature.ReadText());
	}

	[Fact]
	[Trait("Case", "TC-AGENT-009")]
	public async Task ReservedNumber_Fails_AndTheConnectionStays()
	{
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		Assert.Equal(AgentNumbers.FAILURE, (await client.RequestAsync(9, Token)).Type);

		Assert.Empty(await ListAsync(client));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-010")]
	public async Task TokenRequest_WithoutTokenSupport_Fails()
	{
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		AgentMessage reply = await client.RequestAsync(AgentNumbers.ADD_SMARTCARD_KEY, Token, Card("/opt/module.so"));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-011")]
	public async Task Add_WithAnUnknownConstraint_FailsAndAddsNothing()
	{
		PeerDataWriter add = WireKey.Ecdsa().Add("constrained").WriteByte(LIFETIME).WriteUInt32(60).WriteByte(200);
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		AgentMessage reply = await client.RequestAsync(AgentNumbers.ADD_ID_CONSTRAINED, Token, add);

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Empty(await ListAsync(client));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-012")]
	public async Task Add_WithAnUnknownConstraintExtension_FailsAndAddsNothing()
	{
		PeerDataWriter add = WireKey.Ecdsa().Add("constrained").WriteByte(CONSTRAINT_EXTENSION).WriteString("limit@example.com").WriteString("data");
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		AgentMessage reply = await client.RequestAsync(AgentNumbers.ADD_ID_CONSTRAINED, Token, add);

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Empty(await ListAsync(client));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-013")]
	public async Task Add_AKeyAgain_ReplacesItsConstraints()
	{
		WireKey key = WireKey.Ecdsa();
		byte[] data = [1, 2, 3];
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddConstrainedAsync(client, key.Add("limited").WriteByte(LIFETIME).WriteUInt32(60));

		await AddAsync(client, key, "unlimited");
		agent.Time.Advance(TimeSpan.FromSeconds(120));

		Assert.Equal(key.Blob, Assert.Single(await ListAsync(client)).Blob);
		key.Verify(await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign(data)), data);
	}

	private static PeerDataWriter Card(string library) => new PeerDataWriter().WriteString(library).WriteString("123456");

	private static PeerDataWriter SignRequest(byte[] blob) => new PeerDataWriter().WriteString(blob).WriteString("data").WriteUInt32(0);

	private async Task AddAsync(AgentWire client, WireKey key, string comment) =>
		Assert.Equal(AgentNumbers.SUCCESS, (await client.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, key.Add(comment))).Type);

	private async Task AddConstrainedAsync(AgentWire client, PeerDataWriter add) =>
		Assert.Equal(AgentNumbers.SUCCESS, (await client.RequestAsync(AgentNumbers.ADD_ID_CONSTRAINED, Token, add)).Type);

	private async Task<IReadOnlyList<(byte[] Blob, string Comment)>> ListAsync(AgentWire client) =>
		Keys(await client.RequestAsync(AgentNumbers.REQUEST_IDENTITIES, Token));

	private static List<(byte[] Blob, string Comment)> Keys(AgentMessage answer)
	{
		Assert.Equal(AgentNumbers.IDENTITIES_ANSWER, answer.Type);
		PeerDataReader reader = new(answer.Contents);
		uint count = reader.ReadUInt32();
		List<(byte[] Blob, string Comment)> keys = [];

		for (uint i = 0; i < count; i++)
		{
			keys.Add((reader.ReadString().ToArray(), reader.ReadText()));
		}

		return keys;
	}
}
