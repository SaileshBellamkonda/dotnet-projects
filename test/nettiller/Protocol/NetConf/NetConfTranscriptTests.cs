// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// What a transcript of NETCONF holds: each rpc and reply with its message id as correlation (RFC 6241 section 4.1), the capability URNs of the hello (section 8.1), bodies redacted by element name, and no persist token
/// (section 8.4: who holds the token can confirm or cancel the commit).
/// </summary>
public sealed class NetConfTranscriptTests : IDisposable
{
	private const string TOKEN = "netconf-canary-persist-0123456789";

	private const string CONFIG = "<system xmlns=\"urn:example\"><name>kept-name</name><password>canary-password</password><entry secret=\"canary-attribute\"/></system>";

	private readonly NetConfTranscriptFolder _folder = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _folder.Dispose();

	private static NetConfLoopbackConnector Connector()
	{
		NetConfLoopbackConnector connector = new();
		connector.Server.Datastores.Load("running", CONFIG);
		connector.Server.Datastores.Load("candidate", CONFIG);
		return connector;
	}

	[Fact]
	public async Task AGetConfig_IsRecordedAsARequestAndItsReply_AfterTheCapabilitiesOfTheHello()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using (ServiceProvider provider = _folder.Provider(connector))
		{
			_ = await provider.GetRequiredService<INetConfClient>().GetConfigAsync(NetConfTranscriptFolder.Target, NetConfDatastore.Running, cancellationToken: Token);
		}

		List<TranscriptEntry> entries = await _folder.MessagesAsync(Token);

		Assert.Equal([TranscriptDirection.Read, TranscriptDirection.Write, TranscriptDirection.Read], entries.Select(static entry => entry.Direction));
		Assert.Equal("hello", entries[0].Correlation);
		XElement hello = XElement.Parse(entries[0].Text!);
		Assert.Equal("hello", hello.Name.LocalName);
		Assert.All(hello.Descendants().Where(static element => element.Name.LocalName == "capability"), static element => Assert.StartsWith("urn:", element.Value, StringComparison.Ordinal));
		Assert.DoesNotContain("session-id", entries[0].Text!, StringComparison.Ordinal);
		Assert.Equal(entries[1].Correlation, entries[2].Correlation);
		Assert.Equal((string?)XElement.Parse(entries[1].Text!).Attribute("message-id"), entries[1].Correlation);
		Assert.All(entries, static entry => Assert.Equal("netconf.get-config", entry.Operation));
		Assert.Contains("kept-name", entries[2].Text!, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", await _folder.TextAsync(Token), StringComparison.Ordinal);
	}

	[Fact]
	public async Task TheRequestOfAnEdit_IsRedactedByName()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using (ServiceProvider provider = _folder.Provider(connector))
		{
			_ = await provider.GetRequiredService<INetConfClient>().ApplyChangeAsync(NetConfTranscriptFolder.Target, new() { ConfigXml = CONFIG }, Token);
		}

		string text = await _folder.TextAsync(Token);

		Assert.Contains("edit-config", text, StringComparison.Ordinal);
		Assert.Contains("kept-name", text, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("netconf.confirm-commit")]
	[InlineData("netconf.cancel-commit")]
	public async Task ThePersistToken_NeverAppears(string second)
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using (ServiceProvider provider = _folder.Provider(connector))
		{
			INetConfClient client = provider.GetRequiredService<INetConfClient>();
			_ = await client.ApplyConfirmedAsync(NetConfTranscriptFolder.Target, new() { ConfigXml = CONFIG, PersistToken = TOKEN }, cancellationToken: Token);
			_ = second == "netconf.confirm-commit"
				? await client.ConfirmCommitAsync(NetConfTranscriptFolder.Target, TOKEN, cancellationToken: Token)
				: await client.CancelCommitAsync(NetConfTranscriptFolder.Target, TOKEN, cancellationToken: Token);
		}

		string text = await _folder.TextAsync(Token);

		Assert.Contains("persist", text, StringComparison.Ordinal);
		Assert.DoesNotContain(TOKEN, text, StringComparison.Ordinal);
	}

	// A token that the client made is as secret as one of the caller.
	[Fact]
	public async Task TheTokenThatTheClientMade_NeverAppears()
	{
		await using NetConfLoopbackConnector connector = Connector();
		string token;
		await using (ServiceProvider provider = _folder.Provider(connector))
		{
			token = (await provider.GetRequiredService<INetConfClient>().ApplyConfirmedAsync(NetConfTranscriptFolder.Target, new() { ConfigXml = CONFIG }, cancellationToken: Token)).PersistId!;
		}

		Assert.DoesNotContain(token, await _folder.TextAsync(Token), StringComparison.Ordinal);
	}

	// A device can quote what it was sent, also split by a comment or a CDATA section.
	[Theory]
	[InlineData("netconf-canary-persist-0123456789")]
	[InlineData("netconf-canary-<!-- x -->persist-0123456789")]
	[InlineData("netconf-canary-<![CDATA[persist-0123456789]]>")]
	public async Task AReplyThatQuotesTheToken_IsMasked(string quoted)
	{
		await using NetConfLoopbackConnector connector = Connector();
		connector.Server.SetReply(
			"cancel-commit",
			"<rpc-error xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><error-type>protocol</error-type><error-tag>invalid-value</error-tag><error-severity>error</error-severity>"
			+ $"<error-message>no commit {quoted} is pending</error-message></rpc-error>");
		await using (ServiceProvider provider = _folder.Provider(connector))
		{
			_ = await Assert.ThrowsAsync<DeviceConfigException>(() => provider.GetRequiredService<INetConfClient>().CancelCommitAsync(NetConfTranscriptFolder.Target, TOKEN, cancellationToken: Token));
		}

		string text = await _folder.TextAsync(Token);

		Assert.Contains("is pending", text, StringComparison.Ordinal);
		Assert.DoesNotContain("persist-0123456789", text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AReplyThatIsTooLongToRedact_IsRecordedWithoutItsBody()
	{
		await using NetConfLoopbackConnector connector = Connector();
		connector.Server.Inject(NetConfServerFault.OversizedReply);
		connector.Server.OversizedReplyBytes = 2 * 1024 * 1024;
		await using (ServiceProvider provider = _folder.Provider(connector))
		{
			_ = await provider.GetRequiredService<INetConfClient>().GetAsync(NetConfTranscriptFolder.Target, cancellationToken: Token);
		}

		TranscriptEntry reply = (await _folder.MessagesAsync(Token))[^1];

		Assert.StartsWith("[payload withheld: ", reply.Text!, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ARequestThatFails_IsRecordedAsAnErrorOfItsCorrelation()
	{
		await using NetConfLoopbackConnector connector = Connector();
		connector.Server.Inject(NetConfServerFault.CloseMidReply);
		await using (ServiceProvider provider = _folder.Provider(connector))
		{
			_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => provider.GetRequiredService<INetConfClient>().GetAsync(NetConfTranscriptFolder.Target, cancellationToken: Token));
		}

		List<TranscriptEntry> entries = await _folder.EntriesAsync(Token);
		TranscriptEntry sent = entries.Single(static entry => entry.Direction == TranscriptDirection.Write);

		Assert.Contains(entries, entry => entry.Direction == TranscriptDirection.Error && entry.Correlation == sent.Correlation);
	}

	[Fact]
	public async Task AHeldSession_RecordsItsHelloOnce()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using (ServiceProvider provider = _folder.Provider(connector))
		{
			await using INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(NetConfTranscriptFolder.Target, Token);
			_ = await session.GetAsync(cancellationToken: Token);
			_ = await session.GetAsync(cancellationToken: Token);
		}

		List<TranscriptEntry> entries = await _folder.MessagesAsync(Token);

		Assert.Equal(5, entries.Count);
		_ = Assert.Single(entries, static entry => entry.Correlation == "hello");
	}
}
