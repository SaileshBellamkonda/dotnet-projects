// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

using GoldBull.NetTiller.Protocol.NetConf.Loopback;
using GoldBull.NetTiller.Testing;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>A recorded transcript replays through the seam between the rpc layer and the framing and gives the same results, without a device.</summary>
public sealed class NetConfReplayTests : IDisposable
{
	private readonly NetConfTranscriptFolder _folder = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _folder.Dispose();

	private static string Operation(XElement rpc) => "netconf." + rpc.Elements().First().Name.LocalName;

	private static string NameOf(NetConfResult result) => XElement.Parse(result.Xml!).Element(XName.Get("system", "urn:example"))!.Element(XName.Get("name", "urn:example"))!.Value;

	// A held session: two reads and an edit, recorded in one transcript.
	private async Task<(NetConfResult Config, NetConfResult All, NetConfCapabilities Capabilities)> RecordAsync()
	{
		await using NetConfLoopbackConnector connector = new();
		foreach (string datastore in (string[])["running", "candidate"])
		{
			connector.Server.Datastores.Load(datastore, "<system xmlns=\"urn:example\"><name>r1</name><password>canary-password</password></system>");
		}

		await using ServiceProvider provider = _folder.Provider(connector);
		await using INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(NetConfTranscriptFolder.Target, Token);
		NetConfResult config = await session.GetConfigAsync(NetConfDatastore.Running, cancellationToken: Token);
		NetConfResult all = await session.GetAsync(cancellationToken: Token);
		_ = await session.EditConfigAsync(new() { ConfigXml = "<system xmlns=\"urn:example\"><name>r2</name><password>canary-new</password></system>" }, Token);
		return (config, all, session.Capabilities);
	}

	private async Task<(NetConfSession Session, ReplayMessageTransport Replay)> ReplayAsync(ReplayMode mode, NetConfCapabilities capabilities)
	{
		await using FileStream file = Assert.Single(_folder.Files()).OpenRead();
		ReplayMessageTransport replay = await ReplayMessageTransport.FromTranscriptAsync(file, mode, NetConfReplayExchange.Matcher, cancellationToken: Token);
		return (NetConfSession.Over(new NetConfReplayExchange(replay, Operation), capabilities, new(), TimeProvider.System), replay);
	}

	[Fact]
	public async Task ARecordedSession_ReplaysWithTheSameResults()
	{
		(NetConfResult config, NetConfResult all, NetConfCapabilities capabilities) = await RecordAsync();
		Assert.DoesNotContain("canary", await _folder.TextAsync(Token), StringComparison.Ordinal);
		(NetConfSession session, ReplayMessageTransport replay) = await ReplayAsync(ReplayMode.Strict, capabilities);
		await using (session)
		{
			// The second request of the recording is asked first: the message id is not what tells them apart.
			NetConfResult replayedAll = await session.GetAsync(cancellationToken: Token);
			NetConfResult replayedConfig = await session.GetConfigAsync(NetConfDatastore.Running, cancellationToken: Token);

			Assert.Equal(NameOf(config), NameOf(replayedConfig));
			Assert.Equal(NameOf(all), NameOf(replayedAll));
			Assert.Empty(replay.Mismatches);
		}
	}

	[Fact]
	public async Task AnUnexpectedRequest_FailsInStrictMode()
	{
		(_, _, NetConfCapabilities capabilities) = await RecordAsync();
		(NetConfSession session, _) = await ReplayAsync(ReplayMode.Strict, capabilities);
		await using (session)
		{
			_ = await Assert.ThrowsAsync<ReplayMismatchException>(() => session.GetConfigAsync(NetConfDatastore.Candidate, cancellationToken: Token));
		}
	}

	[Fact]
	public async Task ADifferentRequest_IsReportedInTolerantMode()
	{
		(_, _, NetConfCapabilities capabilities) = await RecordAsync();
		(NetConfSession session, ReplayMessageTransport replay) = await ReplayAsync(ReplayMode.Tolerant, capabilities);
		await using (session)
		{
			NetConfResult result = await session.GetConfigAsync(NetConfDatastore.Candidate, cancellationToken: Token);

			Assert.Contains("r1", result.Xml, StringComparison.Ordinal);
			_ = Assert.Single(replay.Mismatches);
		}
	}
}
