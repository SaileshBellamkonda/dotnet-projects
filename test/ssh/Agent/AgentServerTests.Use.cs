// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Agent.Doubles;

namespace GoldBull.Ssh.Agent;

/// <summary>Lifetimes, confirmation and signing (RFC 9987 sections 5.2.7 and 5.6).</summary>
public sealed partial class AgentServerTests
{
	[Fact]
	[Trait("Case", "TC-AGENT-014")]
	public async Task Lifetime_PastIt_TheKeyIsGone()
	{
		WireKey key = WireKey.Ecdsa();
		byte[] data = [1, 2, 3];
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddConstrainedAsync(client, key.Add("short").WriteByte(LIFETIME).WriteUInt32(60));

		agent.Time.Advance(TimeSpan.FromSeconds(59));
		Assert.Single(await ListAsync(client));
		key.Verify(await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign(data)), data);
		agent.Time.Advance(TimeSpan.FromSeconds(2));

		Assert.Empty(await ListAsync(client));
		Assert.Equal(AgentNumbers.FAILURE, (await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign(data))).Type);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-015")]
	public async Task Confirmation_Given_IsAskedForEveryUse()
	{
		WireKey key = WireKey.Ecdsa();
		byte[] data = [1, 2, 3];
		ConfirmationDouble user = new();
		await using AgentHarness agent = new(options => options.Confirmation = user);
		await using AgentWire client = agent.OpenWire();
		await AddConstrainedAsync(client, key.Add("careful").WriteByte(CONFIRM));

		key.Verify(await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign(data)), data);
		key.Verify(await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign(data)), data);

		Assert.Equal(2, user.Asked.Count);
		Assert.All(user.Asked, asked => Assert.Equal(key.Blob, asked.PublicKey.Blob.ToArray()));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-016")]
	public async Task Confirmation_Refused_ComputesNothingAndKeepsTheKey()
	{
		PluginKeyType type = new();
		ConfirmationDouble user = new(answer: false);
		await using AgentHarness agent = new(options => options.Confirmation = user, builder => builder.AddKeyType(AgentHarness.OWNER, type));
		await using AgentWire client = agent.OpenWire();
		await AddConstrainedAsync(client, PluginKeyType.Add("secret", "careful").WriteByte(CONFIRM));

		AgentMessage reply = await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, SignRequest(PluginKeyType.Blob("secret")));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Single(user.Asked);
		Assert.Equal(0, Assert.Single(type.Keys).Signatures);
		Assert.Single(await ListAsync(client));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-017")]
	public async Task Confirmation_WithNothingToAsk_Fails()
	{
		WireKey key = WireKey.Ecdsa();
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddConstrainedAsync(client, key.Add("careful").WriteByte(CONFIRM));

		AgentMessage reply = await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign([1, 2, 3]));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-018")]
	public async Task Sign_CoversExactlyTheDataSent()
	{
		WireKey key = WireKey.Ecdsa(384);
		byte[] data = RandomNumberGenerator.GetBytes(100);
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, key, "signer");

		string algorithm = key.Verify(await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign(data)), data);

		Assert.Equal("ecdsa-sha2-nistp384", algorithm);
	}

	[Theory]
	[InlineData(0x02U, "rsa-sha2-256")]
	[InlineData(0x04U, "rsa-sha2-512")]
	[Trait("Case", "TC-AGENT-019")]
	public async Task Sign_WithAnRsaFlag_UsesItsAlgorithm(uint flags, string expected)
	{
		byte[] data = [1, 2, 3];
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, WireKey.Rsa, "rsa");

		string algorithm = WireKey.Rsa.Verify(await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, WireKey.Rsa.Sign(data, flags)), data);

		Assert.Equal(expected, algorithm);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-020")]
	public Task Sign_AnRsaKeyWithoutAFlag_Fails() => AssertRsaSignFailsAsync(flags: 0);

	[Fact]
	[Trait("Case", "TC-AGENT-022")]
	public Task Sign_AnRsaKeyWithBothFlags_Fails() => AssertRsaSignFailsAsync(flags: 0x06);

	[Fact]
	[Trait("Case", "TC-AGENT-023")]
	public async Task Sign_WithUnsupportedFlags_Fails()
	{
		WireKey ecdsa = WireKey.Ecdsa();
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, WireKey.Rsa, "rsa");
		await AddAsync(client, ecdsa, "ecdsa");

		AgentMessage rsa = await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, WireKey.Rsa.Sign([1], 0x80000000));
		AgentMessage other = await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, ecdsa.Sign([1], 0x02));

		Assert.Equal(AgentNumbers.FAILURE, rsa.Type);
		Assert.Equal(AgentNumbers.FAILURE, other.Type);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-024")]
	public async Task Sign_WithAKeyThatIsNotHeld_Fails()
	{
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, WireKey.Ecdsa(), "held");

		AgentMessage reply = await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, WireKey.Ecdsa().Sign([1]));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
	}

	private async Task AssertRsaSignFailsAsync(uint flags)
	{
		CountingRsaKeyType type = new();
		await using AgentHarness agent = new(
			algorithms: builder => builder.RemoveKeyType(AgentHarness.OWNER, "ssh-rsa").AddKeyType(AgentHarness.OWNER, type));
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, WireKey.Rsa, "rsa");

		AgentMessage reply = await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, WireKey.Rsa.Sign([1, 2, 3], flags));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Equal(0, Assert.Single(type.Keys).Signatures);
	}
}
