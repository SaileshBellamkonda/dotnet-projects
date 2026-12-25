// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

using GoldBull.Ssh.Agent.Doubles;

namespace GoldBull.Ssh.Agent;

/// <summary>Extensions, framing and what the agent keeps (RFC 9987 sections 5, 5.8 and 10).</summary>
public sealed partial class AgentServerTests
{
	private const string ECHO = "echo@example.com";
	private const int LIMIT = 256 * 1024;

	[Fact]
	[Trait("Case", "TC-AGENT-035")]
	public async Task Query_ListsTheBuiltInAndTheAddedExtensions()
	{
		await using AgentHarness agent = new(static options => options.Extensions.Add(new ExtensionDouble(ECHO)));
		await using AgentWire client = agent.OpenWire();

		AgentMessage reply = await client.RequestAsync(AgentNumbers.EXTENSION, Token, new PeerDataWriter().WriteString("query"));

		Assert.Equal(AgentNumbers.EXTENSION_RESPONSE, reply.Type);
		PeerDataReader reader = new(reply.Contents);
		Assert.Equal("query", reader.ReadText());
		List<string> names = [];

		while (reader.Remaining > 0)
		{
			names.Add(reader.ReadText());
		}

		Assert.Equal([ECHO, "query"], names.Order(StringComparer.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-036")]
	public async Task Extension_ThatIsUnknown_Fails()
	{
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		AgentMessage reply = await client.RequestAsync(AgentNumbers.EXTENSION, Token, new PeerDataWriter().WriteString(ECHO));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-037")]
	public async Task Extension_ThatFails_SaysSo()
	{
		ExtensionDouble failing = new(ECHO, static _ => throw new SshException("The extension cannot do it."));
		await using AgentHarness agent = new(options => options.Extensions.Add(failing));
		await using AgentWire client = agent.OpenWire();

		AgentMessage reply = await client.RequestAsync(AgentNumbers.EXTENSION, Token, new PeerDataWriter().WriteString(ECHO));

		Assert.Equal(AgentNumbers.EXTENSION_FAILURE, reply.Type);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-038")]
	public void Extension_WithANameWithoutADomain_StopsTheStart()
	{
		ArgumentException error = Assert.Throws<ArgumentException>(
			static () => new AgentHarness(static options => options.Extensions.Add(new ExtensionDouble("echo"))));

		Assert.Contains("echo", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-039")]
	public async Task Replies_KeepTheOrderOfTheRequests()
	{
		WireKey key = WireKey.Ecdsa();
		TaskCompletionSource<bool> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ConfirmationDouble user = new() { Answer = answer.Task };
		await using AgentHarness agent = new(options => options.Confirmation = user);
		await using AgentWire client = agent.OpenWire();
		await AddConstrainedAsync(client, key.Add("slow").WriteByte(CONFIRM));

		await client.SendAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign([1]));
		await client.SendAsync(AgentNumbers.REQUEST_IDENTITIES, Token);
		await Waiting.UntilAsync(() => !user.Asked.IsEmpty, Token);
		Task<AgentMessage> first = client.ReceiveAsync(Token);
		await Task.Delay(200, Token);
		Assert.False(first.IsCompleted);
		answer.SetResult(true);

		Assert.Equal(AgentNumbers.SIGN_RESPONSE, (await first).Type);
		Assert.Equal(AgentNumbers.IDENTITIES_ANSWER, (await client.ReceiveAsync(Token)).Type);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-040")]
	public async Task Message_OfTheGreatestLength_IsRead_AndALongerOneClosesTheConnection()
	{
		await using AgentHarness agent = new();
		await using AgentWire within = agent.OpenWire();
		await using AgentWire beyond = agent.OpenWire();
		PeerDataWriter contents = new PeerDataWriter().WriteString("pad@example.com");
		contents.WriteRaw(new byte[LIMIT - 1 - contents.ToArray().Length]);

		AgentMessage reply = await within.RequestAsync(AgentNumbers.EXTENSION, Token, contents);
		await beyond.SendBytesAsync(Length(LIMIT + 1), Token);

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		await beyond.ClosedByPeerAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-041")]
	public async Task Message_OfLengthZero_ClosesItsConnectionOnly()
	{
		await using AgentHarness agent = new();
		await using AgentWire faulty = agent.OpenWire();
		await using AgentWire other = agent.OpenWire();

		await faulty.SendBytesAsync(Length(0), Token);

		await faulty.ClosedByPeerAsync(Token);
		Assert.Empty(await ListAsync(other));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-042")]
	public async Task Add_WithAFieldThatRunsPastTheMessage_FailsAndAddsNothing()
	{
		byte[] whole = WireKey.Ecdsa().Add(string.Empty).ToArray();
		// The last four bytes are the length of the empty comment.
		BinaryPrimitives.WriteInt32BigEndian(whole.AsSpan(whole.Length - 4), 1000);
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		AgentMessage reply = await client.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, new PeerDataWriter().WriteRaw(whole));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Empty(await ListAsync(client));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-043")]
	public async Task Add_APrivateValueOfAnotherKey_FailsAndAddsNothing()
	{
		await using AgentHarness agent = new();
		await using AgentWire client = agent.OpenWire();

		AgentMessage reply = await client.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, WireKey.MismatchedEcdsa().Add("mixed"));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Empty(await ListAsync(client));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-044")]
	public async Task Keys_AreCleared_WhenRemovedAndWhenTheAgentStops()
	{
		PluginKeyType type = new();
		await using AgentHarness agent = new(algorithms: builder => builder.AddKeyType(AgentHarness.OWNER, type));
		await using AgentWire client = agent.OpenWire();
		await client.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, PluginKeyType.Add("first", "first"));
		await client.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, PluginKeyType.Add("second", "second"));
		PluginKey[] keys = [.. type.Keys];
		Assert.Equal(2, keys.Length);

		AgentMessage removed = await client.RequestAsync(AgentNumbers.REMOVE_IDENTITY, Token, new PeerDataWriter().WriteString(PluginKeyType.Blob("first")));

		Assert.Equal(AgentNumbers.SUCCESS, removed.Type);
		Assert.All(keys[0].Secret, static value => Assert.Equal(0, value));
		Assert.Equal("second"u8.ToArray(), keys[1].Secret);
		await agent.Agent.DisposeAsync();
		Assert.All(keys[1].Secret, static value => Assert.Equal(0, value));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-045")]
	public async Task Comment_WithControlCharacters_IsEscapedInThePromptAndTheLog()
	{
		WireKey key = WireKey.Ecdsa();
		byte[] data = [1, 2, 3];
		ConfirmationDouble user = new();
		RecordingLogger log = new();
		await using AgentHarness agent = new(options =>
		{
			options.Confirmation = user;
			options.Logger = log;

			// The comment is redacted by default; here it is kept, to see the form in which it reaches the log.
			options.Redactors = NullRedactorProvider.Instance;
		});
		await using AgentWire client = agent.OpenWire();
		await AddConstrainedAsync(client, key.Add("\u001b[2J\nforged").WriteByte(CONFIRM));

		key.Verify(await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign(data)), data);

		foreach (string shown in new[] { Assert.Single(user.Asked).Prompt, log.Text })
		{
			Assert.Contains("forged", shown, StringComparison.Ordinal);
			Assert.DoesNotContain('\u001b', shown);
			Assert.DoesNotContain("\nforged", shown, StringComparison.Ordinal);
		}
	}

	[Fact]
	[Trait("Case", "TC-AGENT-045")]
	public async Task Comment_ThatNamesAPerson_IsRedactedInTheLog()
	{
		const string COMMENT = "alice.example@build.tests.invalid";
		WireKey key = WireKey.Ecdsa();
		byte[] data = [1, 2, 3];
		ConfirmationDouble user = new();
		RecordingLogger log = new();
		await using AgentHarness agent = new(options =>
		{
			options.Confirmation = user;
			options.Logger = log;
		});
		await using AgentWire client = agent.OpenWire();
		await AddConstrainedAsync(client, key.Add(COMMENT).WriteByte(CONFIRM));

		key.Verify(await client.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign(data)), data);

		// The user who confirms has to know the key, and both records are written.
		Assert.Contains(COMMENT, Assert.Single(user.Asked).Prompt, StringComparison.Ordinal);
		Assert.Contains("added the key", log.Text, StringComparison.Ordinal);
		Assert.Contains("asked about a signature", log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("alice", log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("@build", log.Text, StringComparison.Ordinal);
	}

	private static byte[] Length(int value)
	{
		byte[] bytes = new byte[4];
		BinaryPrimitives.WriteInt32BigEndian(bytes, value);

		return bytes;
	}
}
