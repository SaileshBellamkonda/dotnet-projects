// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Agent.Doubles;

namespace GoldBull.Ssh.Agent;

/// <summary>Removing keys, tokens and locking (RFC 9987 sections 5.2.6, 5.4 and 5.7).</summary>
public sealed partial class AgentServerTests
{
	private const string LIBRARY = "/opt/trusted/module.so";

	[Fact]
	[Trait("Case", "TC-AGENT-025")]
	public async Task Remove_AKey_LeavesTheOthers()
	{
		WireKey first = WireKey.Ecdsa();
		WireKey second = WireKey.Ecdsa();
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, first, "first");
		await AddAsync(client, second, "second");

		AgentMessage reply = await client.RequestAsync(AgentNumbers.REMOVE_IDENTITY, Token, new PeerDataWriter().WriteString(first.Blob));

		Assert.Equal(AgentNumbers.SUCCESS, reply.Type);
		Assert.Equal(second.Blob, Assert.Single(await ListAsync(client)).Blob);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-026")]
	public async Task Remove_AKeyThatIsNotHeld_Fails()
	{
		WireKey held = WireKey.Ecdsa();
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, held, "held");

		AgentMessage reply = await client.RequestAsync(AgentNumbers.REMOVE_IDENTITY, Token, new PeerDataWriter().WriteString(WireKey.Ecdsa().Blob));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Equal(held.Blob, Assert.Single(await ListAsync(client)).Blob);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-027")]
	public async Task RemoveAll_AsksNothing()
	{
		ConfirmationDouble user = new(answer: false);
		await using AgentHarness agent = new(options => options.Confirmation = user);
		await using AgentWire client = agent.OpenWire();
		await AddConstrainedAsync(client, WireKey.Ecdsa().Add("first").WriteByte(CONFIRM));
		await AddConstrainedAsync(client, WireKey.Ecdsa().Add("second").WriteByte(CONFIRM));

		AgentMessage reply = await client.RequestAsync(AgentNumbers.REMOVE_ALL_IDENTITIES, Token);

		Assert.Equal(AgentNumbers.SUCCESS, reply.Type);
		Assert.Empty(await ListAsync(client));
		Assert.Empty(user.Asked);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-028")]
	public async Task Token_WithALibraryThatIsNotConfigured_Fails()
	{
		TokenDouble token = new(LIBRARY);
		await using AgentHarness agent = new(options => options.TokenProviders.Add(token));
		await using AgentWire client = agent.OpenWire();

		AgentMessage reply = await client.RequestAsync(AgentNumbers.ADD_SMARTCARD_KEY, Token, Card("/tmp/other/module.so"));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Equal(0, token.Loads);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-029")]
	public async Task Token_Removal_DropsItsKeys_WhateverTheUserSays()
	{
		using PluginKey onToken = new("on-token"u8.ToArray());
		ConfirmationDouble user = new(answer: false);
		await using AgentHarness agent = new(options =>
		{
			options.Confirmation = user;
			options.TokenProviders.Add(new TokenDouble(LIBRARY, onToken));
		});
		await using AgentWire client = agent.OpenWire();
		AgentMessage added = await client.RequestAsync(AgentNumbers.ADD_SMARTCARD_KEY_CONSTRAINED, Token, Card(LIBRARY).WriteByte(CONFIRM));
		Assert.Equal(AgentNumbers.SUCCESS, added.Type);
		Assert.Single(await ListAsync(client));

		AgentMessage removed = await client.RequestAsync(AgentNumbers.REMOVE_SMARTCARD_KEY, Token, Card(LIBRARY));

		Assert.Equal(AgentNumbers.SUCCESS, removed.Type);
		Assert.Empty(await ListAsync(client));
		Assert.Empty(user.Asked);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-030")]
	public async Task Locked_SignsNothingAndListsNothing()
	{
		WireKey key = WireKey.Ecdsa();
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, key, "held");

		await AssertReplyAsync(client, AgentNumbers.LOCK, "open sesame", AgentNumbers.SUCCESS);

		Assert.Equal(AgentNumbers.FAILURE, (await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign([1]))).Type);
		Assert.Empty(await ListAsync(client));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-031")]
	public async Task Unlock_WithThePassphrase_Restores()
	{
		WireKey key = WireKey.Ecdsa();
		byte[] data = [1, 2, 3];
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, key, "held");
		await AssertReplyAsync(client, AgentNumbers.LOCK, "open sesame", AgentNumbers.SUCCESS);

		await AssertReplyAsync(client, AgentNumbers.UNLOCK, "open sesame", AgentNumbers.SUCCESS);

		key.Verify(await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign(data)), data);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-032")]
	public async Task Locked_RefusesAnAdd_AndHonoursARemoval()
	{
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AddAsync(client, WireKey.Ecdsa(), "held");
		await AssertReplyAsync(client, AgentNumbers.LOCK, "open sesame", AgentNumbers.SUCCESS);

		AgentMessage added = await client.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, WireKey.Ecdsa().Add("second"));
		AgentMessage removed = await client.RequestAsync(AgentNumbers.REMOVE_ALL_IDENTITIES, Token);
		await AssertReplyAsync(client, AgentNumbers.UNLOCK, "open sesame", AgentNumbers.SUCCESS);

		Assert.Equal(AgentNumbers.FAILURE, added.Type);
		Assert.Equal(AgentNumbers.SUCCESS, removed.Type);
		Assert.Empty(await ListAsync(client));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-033")]
	public async Task LockAndUnlock_Repeated_Fail()
	{
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		await AssertReplyAsync(client, AgentNumbers.UNLOCK, "first", AgentNumbers.FAILURE);
		await AssertReplyAsync(client, AgentNumbers.LOCK, "first", AgentNumbers.SUCCESS);
		await AssertReplyAsync(client, AgentNumbers.LOCK, "second", AgentNumbers.FAILURE);
		await AssertReplyAsync(client, AgentNumbers.UNLOCK, "first", AgentNumbers.SUCCESS);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-034")]
	public async Task WrongPassphrases_DelayTheNextAttempt_OneSecondMoreEachTime()
	{
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();
		await AssertReplyAsync(client, AgentNumbers.LOCK, "right", AgentNumbers.SUCCESS);

		// Sent at once: the three failures delay the fourth attempt by 1 + 2 + 3 seconds in all.
		byte[] replies = await RepliesAtAsync(client, agent.Time, seconds: 6, "one", "two", "three", "right");

		Assert.Equal([AgentNumbers.FAILURE, AgentNumbers.FAILURE, AgentNumbers.FAILURE, AgentNumbers.SUCCESS], replies);

		// The successful unlock starts again at one second.
		await AssertReplyAsync(client, AgentNumbers.LOCK, "right", AgentNumbers.SUCCESS);
		replies = await RepliesAtAsync(client, agent.Time, seconds: 1, "one", "right");
		Assert.Equal([AgentNumbers.FAILURE, AgentNumbers.SUCCESS], replies);
	}

	private async Task AssertReplyAsync(AgentWire client, byte request, string passphrase, byte expected) =>
		Assert.Equal(expected, (await client.RequestAsync(request, Token, new PeerDataWriter().WriteString(passphrase))).Type);

	/// <summary>
	/// Sends one unlock request for each passphrase and checks that the last reply arrives after exactly
	/// <paramref name="seconds"/> on the agent's clock.
	/// </summary>
	private async Task<byte[]> RepliesAtAsync(AgentWire client, ManualTimeProvider time, int seconds, params string[] passphrases)
	{
		foreach (string passphrase in passphrases)
		{
			await client.SendAsync(AgentNumbers.UNLOCK, Token, new PeerDataWriter().WriteString(passphrase));
		}

		List<byte> replies = [];
		Task reading = Task.Run(
			async () =>
			{
				while (replies.Count < passphrases.Length)
				{
					replies.Add((await client.ReceiveAsync(Token)).Type);
				}
			},
			Token);

		for (int second = 0; second < seconds; second++)
		{
			// Gives the agent the time to set the timer of its next delay.
			await Task.Delay(100, Token);
			Assert.False(reading.IsCompleted, $"The last reply came after {second} of {seconds} seconds.");
			time.Advance(TimeSpan.FromSeconds(1));
		}

		await reading.WaitAsync(Token);

		return [.. replies];
	}
}
