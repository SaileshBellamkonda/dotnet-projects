// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The governance seams of the sample, through the real client: the approval hook is asked about every operation that goes ahead and records its kind, and the command policy refuses a command before anything is sent, so that the
/// refusal is invisible to the hook, the audit sink and the transcript sink.
/// </summary>
public sealed class SampleGovernanceSeamTests
{
	[Fact]
	public async Task SendCommand_AsksTheApprovalHook_AndTheHookAllows()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		using ServiceProvider provider = SampleHost.Build(sample);

		CommandResult result = await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), "show clock", cancellationToken: SampleHost.Ct);

		Assert.Equal("12:00:00", result.Output.Trim());
		Assert.Equal([DeviceOperationKind.SendCommand], sample.Approvals.Kinds);
	}

	[Fact]
	public async Task EveryOperation_IsAskedOfTheApprovalHook_WithItsOwnKind()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00").Respond("show version", "Loopback OS 1.0").Respond("show running-config", "hostname loopback");
		using ServiceProvider provider = SampleHost.Build(sample);
		INetTillerClient client = SampleHost.Client(provider);

		_ = await client.SendCommandAsync(SampleHost.Target(), "show clock", cancellationToken: SampleHost.Ct);
		_ = await client.SendCommandsAsync(SampleHost.Target(), ["show clock", "show version"], cancellationToken: SampleHost.Ct);
		_ = await client.GetConfigAsync(SampleHost.Target(), ConfigSource.Running, SampleHost.Ct);

		Assert.Equal([DeviceOperationKind.SendCommand, DeviceOperationKind.SendCommands, DeviceOperationKind.GetConfig], sample.Approvals.Kinds);
		Assert.Equal(3, sample.Audit.Events.Count);
	}

	[Theory]
	[InlineData("reload")]
	[InlineData("reload in 5")]
	[InlineData("  RELOAD  ")]
	public async Task SendCommand_ThatThePolicyDenies_IsRefusedBeforeAnythingIsSent(string command)
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(SampleHost.PASSWORD), command, cancellationToken: SampleHost.Ct));

		Assert.Contains(CommandPolicyDecision.DENIED_CODE, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(0, sample.Device.Connections);
		Assert.Empty(sample.Device.Commands);
		Assert.Equal(string.Empty, sample.Device.Received);
		Assert.Empty(sample.Approvals.Kinds);
		AuditEvent auditEvent = Assert.Single(sample.Audit.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(CommandPolicyDecision.DENIED_CODE, auditEvent.ReasonCode);
		Assert.Empty(sample.Transcripts.Sessions);
	}

	[Fact]
	public async Task SendCommands_WithOneDeniedCommandAmongOthers_SendsNoneOfThem()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		using ServiceProvider provider = SampleHost.Build(sample);

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await SampleHost.Client(provider).SendCommandsAsync(SampleHost.Target(), ["show clock", "reload"], cancellationToken: SampleHost.Ct));

		Assert.Equal(0, sample.Device.Connections);
		Assert.Empty(sample.Device.Commands);
	}

	[Fact]
	public async Task SendCommand_ThatOnlyLooksLikeTheDeniedOne_IsNotRefused()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show reload-reason", "power cycle");
		using ServiceProvider provider = SampleHost.Build(sample);

		CommandResult result = await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), "show reload-reason", cancellationToken: SampleHost.Ct);

		Assert.Equal("power cycle", result.Output.Trim());
	}

	[Fact]
	public async Task SendCommand_WithTheSampleInTwoCredentialDomains_IsRefusedInBoth_AndTheHookIsAskedOnce()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(sample);
		_ = services.AddNetTiller(serviceKey: "lab").AddSampleParts(sample);
		using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerClient lab = provider.GetRequiredKeyedService<INetTillerClient>("lab");

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), "reload", cancellationToken: SampleHost.Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await lab.SendCommandAsync(SampleHost.Target(), "reload", cancellationToken: SampleHost.Ct));
		_ = await lab.SendCommandAsync(SampleHost.Target(), "show clock", cancellationToken: SampleHost.Ct);

		Assert.Same(sample.Approvals, Assert.Single(provider.GetServices<IApprovalHook>()));
		Assert.Equal([DeviceOperationKind.SendCommand], sample.Approvals.Kinds);
		Assert.Equal(0, sample.Device.OpenConnections);
	}
}
