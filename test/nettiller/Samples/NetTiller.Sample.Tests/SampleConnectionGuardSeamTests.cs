// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The connection guard of the sample, through the real client: a device that refuses the same credentials three times in a row is not asked a fourth time, with a failure of the kind lockout guard and no connection opened, until the
/// credentials change or the host resets the guard. The device that refuses is a scripted factory, so that the order of the calls decides everything and no test waits for anything.
/// </summary>
public sealed class SampleConnectionGuardSeamTests
{
	private const string OTHER_PASSWORD = "An0therS3cret!";

	private const string OTHER_HOST = "other.example.com";

	private static CancellationToken Ct => SampleHost.Ct;

	private static ServiceProvider Build(SampleParts sample, ScriptedRefusalFactory factory)
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static _ => { })
			.AddSampleParts(sample)
			.UseCustomProtocol(SampleNames.OWNER, SampleTransportFactory.Descriptor, factory);
		return services.BuildServiceProvider();
	}

	private static ScriptedRefusalFactory RefusingTheFirst(SampleParts sample, int refusals) => new(new SampleTransportFactory(sample.Device), [.. Enumerable.Repeat(true, refusals)]);

	private static async Task<DeviceAuthenticationException> RefusedAsync(INetTillerClient client, DeviceTarget target) =>
		await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await client.SendCommandAsync(target, "show clock", cancellationToken: Ct));

	private static async Task LockAsync(INetTillerClient client, DeviceTarget target)
	{
		for (int attempt = 0; attempt < LoopbackConnectionGuard.MAX_REFUSALS; attempt++)
		{
			DeviceAuthenticationException refusal = await RefusedAsync(client, target);
			Assert.True(refusal.IsDeviceRefusal);
			Assert.NotEqual(NetTillerFailureKind.LockoutGuard, refusal.FailureKind);
		}
	}

	[Fact]
	public async Task SendCommand_AfterTheDeviceRefusedTheCredentialsThreeTimes_IsRefusedByTheGuard_AndTheDeviceIsNotAsked()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		ScriptedRefusalFactory factory = RefusingTheFirst(sample, LoopbackConnectionGuard.MAX_REFUSALS);
		using ServiceProvider provider = Build(sample, factory);
		INetTillerClient client = SampleHost.Client(provider);
		await LockAsync(client, SampleHost.Target(SampleHost.PASSWORD));

		DeviceAuthenticationException lockout = await RefusedAsync(client, SampleHost.Target(SampleHost.PASSWORD));

		Assert.Equal(NetTillerFailureKind.LockoutGuard, lockout.FailureKind);
		Assert.False(lockout.IsDeviceRefusal);
		Assert.False(lockout.IsRetriable);
		Assert.Contains(LoopbackConnectionGuard.LOCKED_OUT_CODE, lockout.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SampleHost.HOST, lockout.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SampleHost.PASSWORD, lockout.Message, StringComparison.Ordinal);
		Assert.Equal(LoopbackConnectionGuard.MAX_REFUSALS, factory.Requests);
		Assert.Equal(0, sample.Device.Connections);
	}

	[Fact]
	public async Task SendCommand_RefusedByTheGuard_IsAFailureInTheAuditTrail_NotADenial()
	{
		SampleParts sample = new();
		ScriptedRefusalFactory factory = RefusingTheFirst(sample, LoopbackConnectionGuard.MAX_REFUSALS);
		using ServiceProvider provider = Build(sample, factory);
		INetTillerClient client = SampleHost.Client(provider);
		await LockAsync(client, SampleHost.Target());

		_ = await RefusedAsync(client, SampleHost.Target());

		AuditEvent last = sample.Audit.Events[^1];
		Assert.Equal(LoopbackConnectionGuard.MAX_REFUSALS + 1, sample.Audit.Events.Count);
		Assert.Equal(AuditOutcome.Failed, last.Outcome);
		Assert.Equal(NetTillerFailureKind.LockoutGuard, last.FailureKind);
		Assert.Null(last.ReasonCode);
		Assert.Equal(LoopbackConnectionGuard.MAX_REFUSALS + 1, sample.Approvals.Kinds.Count);
	}

	[Fact]
	public async Task SendCommand_WithOtherCredentials_AfterTheLock_IsAllowed_AndTheOldCredentialsStayLocked()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		ScriptedRefusalFactory factory = RefusingTheFirst(sample, LoopbackConnectionGuard.MAX_REFUSALS);
		using ServiceProvider provider = Build(sample, factory);
		INetTillerClient client = SampleHost.Client(provider);
		await LockAsync(client, SampleHost.Target(SampleHost.PASSWORD));

		CommandResult rotated = await client.SendCommandAsync(SampleHost.Target(OTHER_PASSWORD), "show clock", cancellationToken: Ct);
		DeviceAuthenticationException stillLocked = await RefusedAsync(client, SampleHost.Target(SampleHost.PASSWORD));

		Assert.Equal("12:00:00", rotated.Output.Trim());
		Assert.Equal(NetTillerFailureKind.LockoutGuard, stillLocked.FailureKind);
		Assert.Equal(LoopbackConnectionGuard.MAX_REFUSALS + 1, factory.Requests);
	}

	[Fact]
	public async Task SendCommand_AfterAConnectionWasMade_CountsTheRefusalsFromZero()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		ScriptedRefusalFactory factory = new(new SampleTransportFactory(sample.Device), true, true, false, true, true);
		using ServiceProvider provider = Build(sample, factory);
		INetTillerClient client = SampleHost.Client(provider);
		DeviceTarget target = SampleHost.Target(SampleHost.PASSWORD);

		_ = await RefusedAsync(client, target);
		_ = await RefusedAsync(client, target);
		_ = await client.SendCommandAsync(target, "show clock", cancellationToken: Ct);
		_ = await RefusedAsync(client, target);
		_ = await RefusedAsync(client, target);
		CommandResult last = await client.SendCommandAsync(target, "show clock", cancellationToken: Ct);

		Assert.Equal("12:00:00", last.Output.Trim());
		Assert.Equal(6, factory.Requests);
	}

	[Fact]
	public async Task SendCommand_ToAnotherDevice_IsNotAffectedByTheLockOfTheFirst()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		ScriptedRefusalFactory factory = RefusingTheFirst(sample, LoopbackConnectionGuard.MAX_REFUSALS);
		using ServiceProvider provider = Build(sample, factory);
		INetTillerClient client = SampleHost.Client(provider);
		await LockAsync(client, SampleHost.Target(SampleHost.PASSWORD));
		DeviceTarget other = new(OTHER_HOST, Port: SampleHost.PORT, DeviceType: SampleNames.DEVICE_TYPE, Credentials: new DeviceCredentials(Password: SampleHost.PASSWORD));

		CommandResult result = await client.SendCommandAsync(other, "show clock", cancellationToken: Ct);

		Assert.Equal("12:00:00", result.Output.Trim());
		Assert.Equal(LoopbackConnectionGuard.MAX_REFUSALS + 1, factory.Requests);
	}

	[Fact]
	public async Task Reset_OfALockedDevice_LetsTheNextAttemptReachTheDevice()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		ScriptedRefusalFactory factory = RefusingTheFirst(sample, LoopbackConnectionGuard.MAX_REFUSALS);
		using ServiceProvider provider = Build(sample, factory);
		INetTillerClient client = SampleHost.Client(provider);
		DeviceTarget target = SampleHost.Target(SampleHost.PASSWORD);
		await LockAsync(client, target);
		LoopbackConnectionGuard guard = Assert.IsType<LoopbackConnectionGuard>(Assert.Single(provider.GetServices<IConnectionGuard>()));

		guard.Reset($"{SampleHost.HOST}:{SampleHost.PORT}");
		CommandResult result = await client.SendCommandAsync(target, "show clock", cancellationToken: Ct);

		Assert.Equal("12:00:00", result.Output.Trim());
		Assert.Equal(LoopbackConnectionGuard.MAX_REFUSALS + 1, factory.Requests);
	}

	[Fact]
	public async Task SendCommand_InAnotherCredentialDomain_IsNotAffectedByTheLockOfTheDefaultDomain_AndTheDomainsShareOneGuard()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		ScriptedRefusalFactory factory = RefusingTheFirst(sample, LoopbackConnectionGuard.MAX_REFUSALS);
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static _ => { })
			.AddSampleParts(sample)
			.UseCustomProtocol(SampleNames.OWNER, SampleTransportFactory.Descriptor, factory);
		_ = services.AddNetTiller(serviceKey: "lab").AddSampleParts(sample);
		using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerClient lab = provider.GetRequiredKeyedService<INetTillerClient>("lab");
		await LockAsync(SampleHost.Client(provider), SampleHost.Target());

		CommandResult result = await lab.SendCommandAsync(SampleHost.Target(), "show clock", cancellationToken: Ct);

		Assert.IsType<LoopbackConnectionGuard>(Assert.Single(provider.GetServices<IConnectionGuard>()));
		Assert.Equal("12:00:00", result.Output.Trim());
		Assert.Equal(LoopbackConnectionGuard.MAX_REFUSALS, factory.Requests);
	}
}
