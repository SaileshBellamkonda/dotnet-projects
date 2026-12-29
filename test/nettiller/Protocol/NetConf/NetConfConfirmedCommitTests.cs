// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

using static GoldBull.NetTiller.Protocol.NetConf.NetConfTestCapabilities;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the confirmed commit with a persist token (RFC 6241 section 8.4) on the clock of the device.</summary>
public sealed class NetConfConfirmedCommitTests
{
	private static readonly DeviceTarget _target = new("device.invalid") { DeviceType = "generic", Credentials = new("netops") { ClientCertificatePem = "c", ClientCertificateKeyPem = "k" } };

	private static readonly ListLoggerProvider _unread = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static NetConfEditRequest Change => new() { ConfigXml = CHANGE };

	private static ServiceProvider Provider(NetConfLoopbackConnector connector, ListLoggerProvider? log = null)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<INetConfConnector>(connector).AddLogging(log ?? _unread);
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseNetConfProtocol();
		return services.BuildServiceProvider();
	}

	private static string Running(NetConfLoopbackConnector connector) => connector.Server.Datastores.Read("running");

	/// <summary>Confirmed in time from another session, the change stays; the confirmation locks the candidate around its commit.</summary>
	[Fact]
	public async Task ConfirmInTime()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		NetConfResult applied = await client.ApplyConfirmedAsync(_target, Change, cancellationToken: Token);
		connector.Clock.Advance(TimeSpan.FromSeconds(599));
		_ = await client.ConfirmCommitAsync(_target, applied.PersistId!, cancellationToken: Token);
		connector.Clock.Advance(TimeSpan.FromHours(1));

		Assert.Contains("new", Running(connector), StringComparison.Ordinal);
		Assert.Equal(["lock", "edit-config", "commit", "unlock", "close-session", "lock", "commit", "unlock", "close-session"], Operations(connector.Server));
		Assert.Contains(connector.Server.Log, static entry => entry.Text.Contains("confirm-timeout>600<", StringComparison.Ordinal));
	}

	/// <summary>Not confirmed, the device reverts at the timeout the caller chose.</summary>
	[Fact]
	public async Task NotConfirmed_Reverts()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);

		_ = await provider.GetRequiredService<INetConfClient>().ApplyConfirmedAsync(_target, Change, TimeSpan.FromSeconds(30), Token);
		connector.Clock.Advance(TimeSpan.FromSeconds(30));

		Assert.DoesNotContain("new", Running(connector), StringComparison.Ordinal);
	}

	/// <summary>A token of the caller is used; a wrong one is refused and a cancel reverts at once.</summary>
	[Fact]
	public async Task WrongTokenAndCancel()
	{
		const string TOKEN = "caller-token-0123456789";
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		Assert.Equal(TOKEN, (await client.ApplyConfirmedAsync(_target, Change with { PersistToken = TOKEN }, cancellationToken: Token)).PersistId);
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => client.ConfirmCommitAsync(_target, "another-token-0123456789", cancellationToken: Token));
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => client.CancelCommitAsync(_target, "another-token-0123456789", cancellationToken: Token));
		Assert.Contains("new", Running(connector), StringComparison.Ordinal);
		_ = await client.CancelCommitAsync(_target, TOKEN, cancellationToken: Token);

		Assert.DoesNotContain("new", Running(connector), StringComparison.Ordinal);
	}

	private const string RESUMED = "resumed-token-0123456789";

	private const string NC = "xmlns:nc=\"urn:ietf:params:xml:ns:netconf:base:1.0\"";

	private static NetConfEditRequest Repeatable(string config) => new() { ConfigXml = config, PersistToken = RESUMED, ContinuePending = true };

	private static string Users(string user) => $"<users xmlns=\"urn:example\" {NC}>{user}</users>";

	/// <summary>
	/// A repeat of the same request while its commit is pending continues that commit with a follow-up (RFC 6241 section 8.4.1): nothing is reverted, the timer restarts and the token still confirms it. A repeated create or delete is
	/// refused by edit-config (RFC 6241 section 7.2), and the follow-up is sent without the edit.
	/// </summary>
	/// <param name="config">The change that is delivered twice.</param>
	/// <param name="marker">A text of the running configuration.</param>
	/// <param name="present">Whether the change puts the text there.</param>
	[Theory]
	[InlineData(CHANGE, "new", true)]
	[InlineData("<users xmlns=\"urn:example\" xmlns:nc=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><user nc:operation=\"create\"><name>added</name></user></users>", "added", true)]
	[InlineData("<users xmlns=\"urn:example\" xmlns:nc=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><user nc:operation=\"delete\"><name>gone</name></user></users>", "gone", false)]
	public async Task ARepeatedRequest_ContinuesThePendingCommit(string config, string marker, bool present)
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();
		_ = await client.ApplyChangeAsync(_target, new() { ConfigXml = Users("<user><name>gone</name></user>") }, Token);

		_ = await client.ApplyConfirmedAsync(_target, Repeatable(config), cancellationToken: Token);
		connector.Clock.Advance(TimeSpan.FromSeconds(500));
		NetConfResult again = await client.ApplyConfirmedAsync(_target, Repeatable(config), cancellationToken: Token);
		connector.Clock.Advance(TimeSpan.FromSeconds(500));

		Assert.Equal(RESUMED, again.PersistId);
		Assert.Equal(present, Running(connector).Contains(marker, StringComparison.Ordinal));
		_ = await client.ConfirmCommitAsync(_target, RESUMED, cancellationToken: Token);
		connector.Clock.Advance(TimeSpan.FromHours(1));
		Assert.Equal(present, Running(connector).Contains(marker, StringComparison.Ordinal));
	}

	/// <summary>Continued or not, a commit that nobody confirms is reverted, and a later delivery applies the change anew.</summary>
	[Fact]
	public async Task ARepeatedRequest_LeavesTheTimeoutInPlaceAndAppliesAgainAfterTheRevert()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		_ = await client.ApplyConfirmedAsync(_target, Repeatable(CHANGE), TimeSpan.FromSeconds(30), Token);
		_ = await client.ApplyConfirmedAsync(_target, Repeatable(CHANGE), TimeSpan.FromSeconds(30), Token);
		connector.Clock.Advance(TimeSpan.FromSeconds(30));
		Assert.DoesNotContain("new", Running(connector), StringComparison.Ordinal);
		_ = await client.ApplyConfirmedAsync(_target, Repeatable(CHANGE), TimeSpan.FromSeconds(30), Token);

		Assert.Contains("new", Running(connector), StringComparison.Ordinal);
	}

	/// <summary>A commit that is pending under another token, and a repeat that does not ask to continue, are refused and leave the pending commit as it is.</summary>
	/// <param name="token">The token of the second request.</param>
	/// <param name="continues">Whether the second request asks to continue.</param>
	[Theory]
	[InlineData("another-token-0123456789", true)]
	[InlineData(RESUMED, false)]
	public async Task ARequestThatDoesNotMatchThePendingCommit_IsRefused(string token, bool continues)
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();
		_ = await client.ApplyConfirmedAsync(_target, Repeatable(CHANGE), cancellationToken: Token);

		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => client.ApplyConfirmedAsync(_target, Repeatable(CHANGE) with { PersistToken = token, ContinuePending = continues }, cancellationToken: Token));

		Assert.Contains("new", Running(connector), StringComparison.Ordinal);
		_ = await client.ConfirmCommitAsync(_target, RESUMED, cancellationToken: Token);
	}

	/// <summary>A create of data that is there with no commit pending stays refused.</summary>
	[Fact]
	public async Task ACreateOfDataThatExistsWithNothingPending_IsStillRefused()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();
		_ = await client.ApplyChangeAsync(_target, new() { ConfigXml = Users("<user><name>gone</name></user>") }, Token);

		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => client.ApplyConfirmedAsync(_target, Repeatable(Users("<user nc:operation=\"create\"><name>gone</name></user>")), cancellationToken: Token));
	}

	/// <summary>Only a token that the caller holds can name the commit to continue.</summary>
	[Fact]
	public async Task ContinuingWithoutAToken_IsRefused()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);

		_ = await Assert.ThrowsAsync<ArgumentException>(() => provider.GetRequiredService<INetConfClient>().ApplyConfirmedAsync(_target, Change with { ContinuePending = true }, cancellationToken: Token));
	}

	/// <summary>A lost reply of the confirmed commit leaves the outcome unknown, and the failure holds the token to confirm with.</summary>
	[Fact]
	public async Task ALostReply_HandsOutTheToken()
	{
		await using NetConfLoopbackConnector connector = Connector();
		connector.Server.ChannelFaults = ChannelFaultPlan.Empty.CloseMidMessage(4, 5);
		await using ServiceProvider provider = Provider(connector);

		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => provider.GetRequiredService<INetConfClient>().ApplyConfirmedAsync(_target, Change, cancellationToken: Token));

		string token = failure.GetNetConfPersistId()!;
		Assert.NotEmpty(token);
		Assert.DoesNotContain(token, failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>A held session confirms its own commit without persist; disposed before that, the device reverts.</summary>
	/// <param name="confirm">Whether the session confirms.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AHeldSession_ConfirmsItsOwnCommit(bool confirm)
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);

		await using (INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(_target, Token))
		{
			_ = await session.EditConfigAsync(Change, Token);
			_ = await session.CommitAsync(TimeSpan.FromSeconds(60), Token);
			if (confirm)
			{
				_ = await session.CommitAsync(cancellationToken: Token);
			}
		}

		await connector.SessionsEndedAsync(Token);
		Assert.Equal(confirm, Running(connector).Contains("new", StringComparison.Ordinal));
	}

	/// <summary>A timeout out of range, a save with a confirmed commit and a running target are refused without traffic.</summary>
	[Fact]
	public async Task BadRequests_ConnectNothing()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		_ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ApplyConfirmedAsync(_target, Change, TimeSpan.Zero, Token));
		_ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ApplyConfirmedAsync(_target, Change, TimeSpan.FromMilliseconds(1500), Token));
		_ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ApplyConfirmedAsync(_target, Change, TimeSpan.FromHours(2), Token));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.ApplyConfirmedAsync(_target, Change with { SaveToStartup = true }, cancellationToken: Token));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.ApplyConfirmedAsync(_target, Change with { Target = NetConfDatastore.Running }, cancellationToken: Token));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => client.ConfirmCommitAsync(_target, "short", cancellationToken: Token));

		Assert.Equal(0, connector.Server.ConnectionsOpened);
	}
}
