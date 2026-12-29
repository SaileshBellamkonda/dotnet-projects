// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Protocol.NetConf.Loopback.NetConfServerAsserts;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>
/// Tests of the confirmed commit of the server (RFC 6241 section 8.4, with erratum 5790) on a manual clock.
/// </summary>
public sealed class NetConfServerConfirmedCommitTests
{
	private const string OLD = "<x xmlns=\"urn:example\">old</x>";

	private const string NEW = "<x xmlns=\"urn:example\">new</x>";

	private readonly ManualTimeProvider _clock = new();

	private readonly NetConfLoopbackServer _server;

	public NetConfServerConfirmedCommitTests()
	{
		_server = new(_clock, "base:1.1", "candidate:1.0", "confirmed-commit:1.1", "writable-running:1.0");
		_server.Datastores.Load("running", OLD);
		_server.Datastores.Load("candidate", NEW);
	}

	private string Running => _server.Datastores.Read("running");

	private static string Commit(string parameters = "") => $"<commit>{parameters}</commit>";

	private static string Confirmed(string parameters = "") => Commit("<confirmed/>" + parameters);

	private void Advance(int seconds) => _clock.Advance(TimeSpan.FromSeconds(seconds));

	private Task<NetConfServerTestClient> OpenAsync() => NetConfServerTestClient.OpenAsync(_server);

	/// <summary>A following commit confirms: the change stays after the timeout.</summary>
	[Fact]
	public async Task ConfirmInTime()
	{
		await using NetConfServerTestClient client = await OpenAsync();

		Ok(await client.RpcAsync(Confirmed()));
		Advance(599);
		Ok(await client.RpcAsync(Commit()));
		Advance(1000);

		Assert.Equal(NEW, Running);
	}

	/// <summary>Without a confirmation the earlier running configuration comes back after the timeout, 600 seconds by default.</summary>
	/// <param name="parameters">The parameters of the commit.</param>
	/// <param name="timeout">The timeout they amount to.</param>
	[Theory]
	[InlineData("", 600)]
	[InlineData("<confirm-timeout>30</confirm-timeout>", 30)]
	public async Task TheTimeout_Reverts(string parameters, int timeout)
	{
		await using NetConfServerTestClient client = await OpenAsync();

		Ok(await client.RpcAsync(Confirmed(parameters)));
		Advance(timeout - 1);
		Assert.Equal(NEW, Running);
		Advance(1);

		Assert.Equal(OLD, Running);
		Ok(await client.RpcAsync("<commit/>"));
		Assert.Equal(OLD, Running);
	}

	/// <summary>Without <c>persist</c> the end of the session reverts.</summary>
	[Fact]
	public async Task TheEndOfTheSession_Reverts()
	{
		NetConfServerTestClient client = await OpenAsync();
		Ok(await client.RpcAsync(Confirmed()));

		await client.DisposeAsync();

		Assert.Equal(OLD, Running);
	}

	/// <summary>With <c>persist</c> the commit survives its session, <c>kill-session</c> too (erratum 5790), and another session confirms it with <c>persist-id</c>.</summary>
	[Fact]
	public async Task Persist_SurvivesTheSession()
	{
		await using NetConfServerTestClient first = await OpenAsync();
		await using NetConfServerTestClient second = await OpenAsync();
		Ok(await first.RpcAsync(Confirmed("<persist>token-1</persist>")));

		Ok(await second.RpcAsync($"<kill-session><session-id>{first.SessionId}</session-id></kill-session>"));
		Assert.Equal(NEW, Running);
		Error(await second.RpcAsync(Commit()), "invalid-value");
		Error(await second.RpcAsync(Commit("<persist-id>wrong</persist-id>")), "invalid-value");
		Ok(await second.RpcAsync(Commit("<persist-id>token-1</persist-id>")));
		Advance(1000);

		Assert.Equal(NEW, Running);
	}

	/// <summary><c>cancel-commit</c> reverts at once; a persisted one needs its token, another one the issuing session.</summary>
	/// <param name="persist">Whether the commit persists.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CancelCommit(bool persist)
	{
		await using NetConfServerTestClient first = await OpenAsync();
		await using NetConfServerTestClient second = await OpenAsync();
		Error(await first.RpcAsync("<cancel-commit/>"), "operation-failed");
		Ok(await first.RpcAsync(Confirmed(persist ? "<persist>token-1</persist>" : string.Empty)));

		if (persist)
		{
			Error(await second.RpcAsync("<cancel-commit><persist-id>wrong</persist-id></cancel-commit>"), "invalid-value");
			Ok(await second.RpcAsync("<cancel-commit><persist-id>token-1</persist-id></cancel-commit>"));
		}
		else
		{
			Error(await second.RpcAsync("<cancel-commit/>"), "operation-failed");
			Ok(await first.RpcAsync("<cancel-commit/>"));
		}

		Assert.Equal(OLD, Running);
	}

	/// <summary>A second confirmed commit restarts the timer, and the revert still goes back to where it began.</summary>
	[Fact]
	public async Task ASecondConfirmedCommit_ExtendsTheTimer()
	{
		await using NetConfServerTestClient client = await OpenAsync();
		Ok(await client.RpcAsync(Confirmed("<confirm-timeout>30</confirm-timeout>")));
		Advance(20);
		Ok(await client.RpcAsync(Confirmed("<confirm-timeout>30</confirm-timeout>")));

		Advance(29);
		Assert.Equal(NEW, Running);
		Advance(1);

		Assert.Equal(OLD, Running);
	}

	/// <summary>Section 7.5: running is not locked while another session has a confirmed commit pending.</summary>
	[Fact]
	public async Task APendingCommit_RefusesTheLockOfRunning()
	{
		await using NetConfServerTestClient first = await OpenAsync();
		await using NetConfServerTestClient second = await OpenAsync();
		const string LOCK = "<lock><target><running/></target></lock>";
		Ok(await first.RpcAsync(Confirmed()));

		Error(await second.RpcAsync(LOCK), "lock-denied");
		Ok(await first.RpcAsync(Commit()));

		Ok(await second.RpcAsync(LOCK));
	}

	/// <summary>A token without a pending commit and a timeout of zero are invalid values.</summary>
	/// <param name="operation">The operation.</param>
	[Theory]
	[InlineData("<commit><persist-id>none</persist-id></commit>")]
	[InlineData("<commit><confirmed/><confirm-timeout>0</confirm-timeout></commit>")]
	public async Task BadParameters(string operation)
	{
		await using NetConfServerTestClient client = await OpenAsync();

		Error(await client.RpcAsync(operation), "invalid-value");
	}
}
