// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Xml.Linq;

using static GoldBull.NetTiller.Protocol.NetConf.Loopback.NetConfServerAsserts;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>
/// Tests of the locks of the server (RFC 6241 sections 7.5 and 7.6), their end with a session and <c>kill-session</c> (section 7.9).
/// </summary>
public sealed class NetConfServerLockTests
{
	private static NetConfLoopbackServer Server() => new(null, "base:1.1", "candidate:1.0", "writable-running:1.0", "startup:1.0");

	private static string Lock(string datastore) => $"<lock><target><{datastore}/></target></lock>";

	private static string Unlock(string datastore) => $"<unlock><target><{datastore}/></target></unlock>";

	private static string Edit(string datastore) => $"<edit-config><target><{datastore}/></target><config><x xmlns=\"urn:example\"/></config></edit-config>";

	private static string Owner(XElement reply) => reply.Descendants(NetConfServerTestClient.Base + "session-id").Single().Value;

	/// <summary>Section 7.5: a held lock is denied, to its owner too, and names the owner.</summary>
	/// <param name="datastore">The datastore.</param>
	[Theory]
	[InlineData("running")]
	[InlineData("candidate")]
	[InlineData("startup")]
	public async Task AHeldLock_IsDeniedAndNamesItsOwner(string datastore)
	{
		NetConfLoopbackServer server = Server();
		await using NetConfServerTestClient owner = await NetConfServerTestClient.OpenAsync(server);
		await using NetConfServerTestClient other = await NetConfServerTestClient.OpenAsync(server);

		Ok(await owner.RpcAsync(Lock(datastore)));

		foreach (NetConfServerTestClient asking in new[] { owner, other })
		{
			XElement reply = await asking.RpcAsync(Lock(datastore));
			Error(reply, "lock-denied");
			Assert.Equal(owner.SessionId.ToString(CultureInfo.InvariantCulture), Owner(reply));
		}

		Assert.Equal(owner.SessionId, server.Locks.Owner(datastore));
	}

	/// <summary>A lock of something that is no NETCONF session is named with the session id 0.</summary>
	[Fact]
	public async Task ALockHeldOutsideNetconf_HasTheSessionIdZero()
	{
		NetConfLoopbackServer server = Server();
		server.Locks.HoldForOther("running");
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		Assert.Equal("0", Owner(await client.RpcAsync(Lock("running"))));
	}

	/// <summary>Sections 7.5 and 7.6: a lock keeps other sessions out of the datastore, and only its owner releases it.</summary>
	[Fact]
	public async Task ALock_KeepsOthersOut()
	{
		NetConfLoopbackServer server = Server();
		await using NetConfServerTestClient owner = await NetConfServerTestClient.OpenAsync(server);
		await using NetConfServerTestClient other = await NetConfServerTestClient.OpenAsync(server);

		Error(await owner.RpcAsync(Unlock("candidate")), "operation-failed");
		Ok(await owner.RpcAsync(Lock("candidate")));

		Error(await other.RpcAsync(Unlock("candidate")), "operation-failed");
		Error(await other.RpcAsync(Edit("candidate")), "in-use");
		Error(await other.RpcAsync("<commit/>"), "in-use");
		Error(await other.RpcAsync("<discard-changes/>"), "in-use");
		Ok(await owner.RpcAsync(Edit("candidate")));
		Ok(await owner.RpcAsync(Unlock("candidate")));
		Ok(await other.RpcAsync(Edit("candidate")));
	}

	/// <summary>Sections 7.5 and 8.3.5.2: a changed candidate is not locked, and releasing its lock discards what was not committed.</summary>
	[Fact]
	public async Task TheCandidate_AndItsUncommittedChanges()
	{
		NetConfLoopbackServer server = Server();
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		Ok(await client.RpcAsync(Edit("candidate")));
		Error(await client.RpcAsync(Lock("candidate")), "lock-denied");
		Ok(await client.RpcAsync("<discard-changes/>"));
		Ok(await client.RpcAsync(Lock("candidate")));
		Ok(await client.RpcAsync(Edit("candidate")));
		Ok(await client.RpcAsync(Unlock("candidate")));

		Assert.Empty(server.Datastores.Read("candidate"));
	}

	/// <summary>Section 7.5: the end of a session releases its locks, however it ends.</summary>
	/// <param name="close">Whether the session is closed with <c>close-session</c> or by the loss of its stream.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TheEndOfASession_ReleasesItsLocks(bool close)
	{
		NetConfLoopbackServer server = Server();
		NetConfServerTestClient owner = await NetConfServerTestClient.OpenAsync(server);
		Ok(await owner.RpcAsync(Lock("running")));

		if (close)
		{
			Ok(await owner.RpcAsync("<close-session/>"));
		}

		await owner.DisposeAsync();

		Assert.Null(server.Locks.Owner("running"));
	}

	/// <summary>Section 7.9: <c>kill-session</c> closes another session and releases its locks; the own and an unknown id are invalid.</summary>
	[Fact]
	public async Task KillSession()
	{
		NetConfLoopbackServer server = Server();
		await using NetConfServerTestClient victim = await NetConfServerTestClient.OpenAsync(server);
		await using NetConfServerTestClient killer = await NetConfServerTestClient.OpenAsync(server);
		Ok(await victim.RpcAsync(Lock("running")));

		Error(await killer.RpcAsync($"<kill-session><session-id>{killer.SessionId}</session-id></kill-session>"), "invalid-value");
		Error(await killer.RpcAsync("<kill-session><session-id>999</session-id></kill-session>"), "invalid-value");
		Ok(await killer.RpcAsync($"<kill-session><session-id>{victim.SessionId}</session-id></kill-session>"));

		Assert.True(await victim.IsClosedAsync());
		Ok(await killer.RpcAsync(Lock("running")));
	}
}
