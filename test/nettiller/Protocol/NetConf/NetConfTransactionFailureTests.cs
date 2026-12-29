// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

using Microsoft.Extensions.Logging.Abstractions;

using static GoldBull.NetTiller.Protocol.NetConf.NetConfTestCapabilities;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of what a transaction does when a step fails: what is sent after it, what stays locked and what the failure says of the device.</summary>
public sealed class NetConfTransactionFailureTests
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

	private const string ERROR = "<rpc-error xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><error-tag>operation-failed</error-tag><error-severity>error</error-severity></rpc-error>";

	/// <summary>An error reply at each step: the cleanup that follows, and no impact, as running is as it was.</summary>
	/// <param name="step">The step that fails.</param>
	/// <param name="expected">The operations the device gets.</param>
	[Theory]
	[InlineData("lock", "lock,close-session")]
	[InlineData("edit-config", "lock,edit-config,discard-changes,unlock,close-session")]
	[InlineData("validate", "lock,edit-config,validate,discard-changes,unlock,close-session")]
	[InlineData("commit", "lock,edit-config,validate,commit,discard-changes,unlock,close-session")]
	public async Task AnErrorReply(string step, string expected)
	{
		ArgumentNullException.ThrowIfNull(expected);
		await using NetConfLoopbackConnector connector = Connector();
		connector.Server.SetReply(step, ERROR);
		await using ServiceProvider provider = Provider(connector);

		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => provider.GetRequiredService<INetConfClient>().ApplyChangeAsync(_target, Change with { Validate = true }, Token));

		Assert.Equal(expected.Split(','), Operations(connector.Server));
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
		Assert.Null(connector.Server.Locks.Owner("candidate"));
	}

	/// <summary>An edit of running without rollback may have applied a part.</summary>
	/// <param name="rollback">Whether the device has rollback-on-error.</param>
	/// <param name="impact">The expected impact.</param>
	[Theory]
	[InlineData(true, DeviceStateImpact.None)]
	[InlineData(false, DeviceStateImpact.Unknown)]
	public async Task AFailedEditOfRunning(bool rollback, DeviceStateImpact impact)
	{
		await using NetConfLoopbackConnector connector = rollback ? Connector("writable-running:1.0", "rollback-on-error:1.0") : Connector("writable-running:1.0");
		connector.Server.SetReply("edit-config", "<rpc-error xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><error-tag>in-use</error-tag><error-severity>error</error-severity></rpc-error>");
		await using ServiceProvider provider = Provider(connector);

		DeviceBusyException failure = await Assert.ThrowsAsync<DeviceBusyException>(
			() => provider.GetRequiredService<INetConfClient>().ApplyChangeAsync(_target, Change with { Target = NetConfDatastore.Running }, Token));

		Assert.Equal(impact, failure.DeviceStateImpact);
		Assert.Equal(["lock", "edit-config", "unlock", "close-session"], Operations(connector.Server));
	}

	/// <summary>A reply that never comes: before the commit the state is unknown, from the commit on the outcome is; nothing more is sent on the broken session.</summary>
	/// <param name="message">The message of the server that is lost: 1 is its hello, 2 the reply to lock.</param>
	/// <param name="failure">The type of the failure.</param>
	/// <param name="impact">The expected impact.</param>
	/// <param name="last">The last operation the device gets.</param>
	[Theory]
	[InlineData(2, typeof(DeviceReadTimeoutException), DeviceStateImpact.None, "lock")]
	[InlineData(3, typeof(DeviceReadTimeoutException), DeviceStateImpact.Unknown, "edit-config")]
	[InlineData(4, typeof(DeviceCommitOutcomeUnknownException), DeviceStateImpact.Unknown, "commit")]
	public async Task ALostReply(int message, Type failure, DeviceStateImpact impact, string last)
	{
		ManualTimeProvider time = new();
		await using NetConfLoopbackConnector connector = Connector();
		connector.Server.ChannelFaults = ChannelFaultPlan.Empty.DropMessage(message);
		await using NetConfSession session = await OpenAsync(connector, time);
		bool written = false;

		Task<NetConfResult> run = NetConfTransaction.RunAsync(session, Change, NetConfEditBuilder.Prepare(Change, 1 << 20), confirmed: null, () => written = true, NullLogger.Instance, Token);
		await AdvanceWhileStalledAsync(time, run);
		NetTillerException thrown = await Assert.ThrowsAnyAsync<NetTillerException>(() => run);

		Assert.IsType(failure, thrown);
		Assert.Equal(impact, thrown.DeviceStateImpact);
		Assert.Equal(last, Operations(connector.Server)[^1]);
		Assert.True(session.IsBroken);
		Assert.Equal(message > 2, written);
	}

	/// <summary>The impact after the first write is unknown through the runner too, whatever breaks.</summary>
	[Fact]
	public async Task ABrokenSessionAfterTheEdit_HasUnknownImpact()
	{
		await using NetConfLoopbackConnector connector = Connector();
		connector.Server.ChannelFaults = ChannelFaultPlan.Empty.CorruptFraming(3);
		await using ServiceProvider provider = Provider(connector);

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => provider.GetRequiredService<INetConfClient>().ApplyChangeAsync(_target, Change, Token));

		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
	}

	/// <summary>A change counts as sent from the moment its first byte may leave, so a connection that breaks while the edit is sent leaves the state unknown.</summary>
	[Fact]
	public async Task ABreakWhileTheEditIsSent_CountsAsSent()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using NetConfBreakingStream stream = new(await connector.ConnectAsync(null!, Token), "<edit-config");
		await using NetConfSession session = await NetConfSession.OpenAsync(stream, new(), TimeProvider.System, Token);
		bool written = false;

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(
			() => NetConfTransaction.RunAsync(session, Change, NetConfEditBuilder.Prepare(Change, 1 << 20), confirmed: null, () => written = true, NullLogger.Instance, Token));

		Assert.True(written);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
	}

	/// <summary>A save that fails after the commit says that the device changed.</summary>
	[Fact]
	public async Task AFailedSave_SaysTheChangeIsCommitted()
	{
		await using NetConfLoopbackConnector connector = Connector();
		connector.Server.SetReply("copy-config", ERROR);
		await using ServiceProvider provider = Provider(connector);

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(
			() => provider.GetRequiredService<INetConfClient>().ApplyChangeAsync(_target, Change with { SaveToStartup = true }, Token));

		Assert.Equal((DeviceStateImpact.Changed, false), (failure.DeviceStateImpact, failure.IsRetriable));
		Assert.Contains("new", connector.Server.Datastores.Read("running"), StringComparison.Ordinal);
	}

	/// <summary>300 runs with a fault at a random point. Whatever happens: a failure of the library, no lock of an ended session, and a candidate that equals running.</summary>
	[Fact]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fixed seed makes the same faults on every run.")]
	public async Task RandomFaults_KeepTheInvariants()
	{
		Random random = new(20261228);
		for (int run = 0; run < 300; run++)
		{
			int message = random.Next(2, 8);
			int kind = random.Next(5);
			ManualTimeProvider time = new();
			NetConfLoopbackConnector connector = Connector();
			connector.Server.ChannelFaults = kind switch
			{
				0 => ChannelFaultPlan.Empty.DropMessage(message),
				1 => ChannelFaultPlan.Empty.DelayMessage(message, TimeSpan.FromMilliseconds(1)),
				2 => ChannelFaultPlan.Empty.CorruptFraming(message),
				3 => ChannelFaultPlan.Empty.CloseMidMessage(message, random.Next(1, 30)),
				_ => ChannelFaultPlan.Empty.Truncate(message, random.Next(1, 30)),
			};
			Exception? failure;
			await using (NetConfSession session = await OpenAsync(connector, time))
			{
				NetConfEditRequest request = Change with { Validate = true };
				Task<NetConfResult> apply = NetConfTransaction.RunAsync(session, request, NetConfEditBuilder.Prepare(request, 1 << 20), confirmed: null, static () => { }, NullLogger.Instance, Token);
				await AdvanceWhileStalledAsync(time, apply);
				failure = await Record.ExceptionAsync(() => apply);
				await AdvanceWhileStalledAsync(time, session.CloseAsync().AsTask());
			}

			await connector.DisposeAsync();
			string at = $"run {run}: fault {kind} at message {message}, {failure?.GetType().Name}";
			Assert.True(failure is null or NetTillerException, at);
			Assert.True(connector.Server.Locks.Owner("candidate") is null, at);
			Assert.True(connector.Server.Datastores.Read("candidate") == connector.Server.Datastores.Read("running"), at);
			bool committed = connector.Server.Datastores.Read("running").Contains("new", StringComparison.Ordinal);
			Assert.True(failure is not null || committed, at);
			Assert.True(!committed || failure is null or DeviceCommitOutcomeUnknownException, at);
		}
	}
}
