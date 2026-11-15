// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The session write gate of the sample, through the real client and the loopback device: it refuses the text of a dangerous command inside the session, so that nothing of it reaches the device, on a call of the client and on a
/// session that a caller holds, which the command policy of the sample cannot see. The refusal is fixed text with the reason code, leaves the session usable, and is one audit event with the outcome denied.
/// </summary>
public sealed class SampleWriteGateSeamTests
{
	private const string DENIED_CODE = "sample.dangerous-command";

	private static CancellationToken Ct => SampleHost.Ct;

	private static ServiceProvider BuildWithTwoDomains(SampleParts sample)
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(sample);
		_ = services.AddNetTiller(serviceKey: "lab").AddSampleParts(sample);
		return services.BuildServiceProvider();
	}

	[Theory]
	[InlineData("erase startup-config")]
	[InlineData("  write erase  ")]
	[InlineData("FORMAT flash:")]
	[InlineData("delete /force flash:config.text")]
	public async Task SendCommand_ThatOnlyTheGateRefuses_IsRefusedInsideTheSession_AndNoTextOfItReachesTheDevice(string command)
	{
		ArgumentNullException.ThrowIfNull(command);
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), command, cancellationToken: Ct));

		Assert.Contains(DENIED_CODE, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(CommandPolicyDecision.DENIED_CODE, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(command.Trim(), failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain(command.Trim(), sample.Device.Received, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(1, sample.Device.Connections);
		Assert.Equal(0, sample.Device.OpenConnections);
		Assert.Equal([DeviceOperationKind.SendCommand], sample.Approvals.Kinds);
		AuditEvent auditEvent = Assert.Single(sample.Audit.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(DENIED_CODE, auditEvent.ReasonCode);
	}

	[Fact]
	public async Task SendCommands_WithARefusedCommandAmongOthers_SendsOnlyTheCommandsBeforeIt()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00").Respond("show version", "Loopback OS 1.0");
		using ServiceProvider provider = SampleHost.Build(sample);

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await SampleHost.Client(provider).SendCommandsAsync(SampleHost.Target(), ["show clock", "write erase", "show version"], cancellationToken: Ct));

		Assert.Contains("show clock", sample.Device.Commands);
		Assert.DoesNotContain("write erase", sample.Device.Commands);
		Assert.DoesNotContain("show version", sample.Device.Commands);
		Assert.Equal(0, sample.Device.OpenConnections);
	}

	/// <summary>
	/// The policy of the sample refuses <c>reload</c> before a call of the client starts, and cannot see the same command sent on a session that a caller holds. The gate is asked inside the session, so it refuses it there, and the
	/// session stays usable: the commands before and after the refusal run on the one connection.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WithReloadOnTheSessionOfTheCaller_IsRefusedByTheGate_AndTheSessionStaysUsable()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		using ServiceProvider provider = SampleHost.Build(sample);
		DeviceUnsupportedException? refusal = null;

		string[] outputs = await SampleHost.Client(provider).ExecuteAsync(
			SampleHost.Target(),
			async (session, token) =>
			{
				CommandResult before = await session.SendCommandAsync("show clock", null, token);
				try
				{
					_ = await session.SendCommandAsync("reload", null, token);
				}
				catch (DeviceUnsupportedException failure)
				{
					refusal = failure;
				}

				CommandResult after = await session.SendCommandAsync("show clock", null, token);
				string[] seen = [before.Output.Trim(), after.Output.Trim()];
				return seen;
			},
			Ct);

		Assert.Equal(["12:00:00", "12:00:00"], outputs);
		Assert.NotNull(refusal);
		Assert.Contains(DENIED_CODE, refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", refusal.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(1, sample.Device.Connections);
		Assert.Equal(["show clock", "show clock"], sample.Device.Commands.Where(static command => command.StartsWith("show", StringComparison.Ordinal)));
		Assert.DoesNotContain("reload", sample.Device.Received, StringComparison.OrdinalIgnoreCase);
		AuditEvent auditEvent = Assert.Single(sample.Audit.Events);
		Assert.Equal(DeviceOperationKind.Execute, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(DENIED_CODE, auditEvent.ReasonCode);
	}

	[Fact]
	public async Task ExecuteAsync_WithARawWriteThatHoldsADangerousLine_IsRefusedByTheGate()
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await SampleHost.Client(provider).ExecuteAsync(SampleHost.Target(), async (session, token) =>
			{
				await session.WriteAsync("show clock\r\nerase startup-config\r\n", token);
				return 0;
			}, Ct));

		Assert.Contains(DENIED_CODE, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("erase", sample.Device.Received, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("show clock", sample.Device.Received, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("show erase-log")]
	[InlineData("formatted")]
	[InlineData("erased")]
	public async Task SendCommand_ThatOnlyLooksLikeAListedOne_IsNotRefused(string command)
	{
		SampleParts sample = new();
		_ = sample.Device.Respond(command, "ok");
		using ServiceProvider provider = SampleHost.Build(sample);

		CommandResult result = await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), command, cancellationToken: Ct);

		Assert.Equal("ok", result.Output.Trim());
		Assert.Equal(AuditOutcome.Succeeded, Assert.Single(sample.Audit.Events).Outcome);
	}

	[Fact]
	public async Task SendCommand_WithTheSampleInTwoCredentialDomains_IsRefusedInBoth_ByTheOneGate()
	{
		SampleParts sample = new();
		using ServiceProvider provider = BuildWithTwoDomains(sample);
		INetTillerClient lab = provider.GetRequiredKeyedService<INetTillerClient>("lab");

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), "erase startup-config", cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await lab.SendCommandAsync(SampleHost.Target(), "erase startup-config", cancellationToken: Ct));

		Assert.IsType<LoopbackWriteGate>(Assert.Single(provider.GetServices<ISessionWriteGate>()));
		Assert.DoesNotContain("erase", sample.Device.Received, StringComparison.OrdinalIgnoreCase);
	}
}
