// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Agent.Doubles;

namespace GoldBull.Ssh.Agent;

/// <summary>What the agent holds and serves at most (RFC 9987 sections 5 and 10).</summary>
public sealed partial class AgentServerTests
{
	[Fact]
	[Trait("Case", "TC-AGENT-040")]
	public async Task Add_BeyondTheGreatestNumberOfKeys_Fails_AndAHeldKeyCanBeAddedAgain()
	{
		WireKey held = WireKey.Ecdsa();
		await using AgentHarness agent = new(static options => options.MaximumIdentities = 1);
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, held, "first");

		AgentMessage reply = await client.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, WireKey.Ecdsa().Add("second"));
		await AddAsync(client, held, "again");

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Equal("again", Assert.Single(await ListAsync(client)).Comment);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-040")]
	public async Task Add_ThatWouldMakeTheListLongerThanAMessage_Fails()
	{
		string comment = new('c', 420);
		await using AgentHarness agent = new(static options => options.MaximumMessageLength = 1024);
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, WireKey.Ecdsa(), comment);

		AgentMessage reply = await client.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, WireKey.Ecdsa().Add(comment));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Single(await ListAsync(client));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-040")]
	public async Task Connection_BeyondTheGreatestNumber_IsClosed()
	{
		await using AgentHarness agent = new(static options => options.MaximumConnections = 1);
		await using AgentWire first = agent.OpenWire();
		Assert.Empty(await ListAsync(first));

		await using AgentWire second = agent.OpenWire();

		await second.ClosedByPeerAsync(Token);
		Assert.Empty(await ListAsync(first));
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2012:Use ValueTasks correctly", Justification = "Awaited once.")]
	[Trait("Case", "TC-AGENT-030")]
	public async Task Lock_WhileTheUserIsAsked_SignsNothing()
	{
		WireKey key = WireKey.Ecdsa();
		TaskCompletionSource<bool> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ConfirmationDouble user = new() { Answer = answer.Task };
		await using AgentHarness agent = new(options => options.Confirmation = user);
		await using AgentWire asking = agent.OpenWire();
		await using AgentWire other = agent.OpenWire();
		await AddConstrainedAsync(asking, key.Add("careful").WriteByte(CONFIRM));
		await asking.SendAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign([1]));
		await Waiting.UntilAsync(() => !user.Asked.IsEmpty, Token);

		await AssertReplyAsync(other, AgentNumbers.LOCK, "open sesame", AgentNumbers.SUCCESS);
		answer.SetResult(true);

		Assert.Equal(AgentNumbers.FAILURE, (await asking.ReceiveAsync(Token)).Type);
	}
}
