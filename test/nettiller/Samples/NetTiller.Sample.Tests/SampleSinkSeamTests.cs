// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The sinks of the sample, through the real client: the transcript sink gets what a session wrote and read with the secrets of the connection already masked, and the audit sink gets one event for every operation.
/// </summary>
public sealed class SampleSinkSeamTests
{
	[Fact]
	public async Task SendCommand_GivesTheTranscriptSinkOneSession_WithTheEntriesOfTheConversation()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		using ServiceProvider provider = SampleHost.Build(sample);

		_ = await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), "show clock", cancellationToken: SampleHost.Ct);

		RecordedTranscript session = Assert.Single(sample.Transcripts.Sessions);
		Assert.Equal(SampleNames.DEVICE_TYPE, session.Info.DeviceType);
		Assert.Equal(TranscriptKind.Cli, session.Info.Kind);
		Assert.NotEqual(Guid.Empty, session.Info.SessionId);
		// The client records what the device printed (the echo of the command and its output) and the logout; the commands it sends are not recorded unless a caller of the session asks for them.
		Assert.Contains(session.Entries, static entry => entry.Direction == TranscriptDirection.Read && entry.Text is not null && entry.Text.Contains("show clock", StringComparison.Ordinal));
		Assert.Contains(session.Entries, static entry => entry.Direction == TranscriptDirection.Read && entry.Text is not null && entry.Text.Contains("12:00:00", StringComparison.Ordinal));
		Assert.Contains(session.Entries, static entry => entry.Direction == TranscriptDirection.Write && entry.Text is not null && entry.Text.Contains(LoopbackDevice.LOGOUT_COMMAND, StringComparison.Ordinal));
		Assert.Contains(session.Entries, static entry => entry.Direction == TranscriptDirection.Close);
		Assert.True(session.IsDisposed);
	}

	[Fact]
	public async Task SendCommand_WhenTheDevicePrintsTheSecretOfTheConnection_GivesTheSinkTextWithoutIt()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show banner", $"Welcome back {SampleHost.PASSWORD} to the loopback");
		using ServiceProvider provider = SampleHost.Build(sample);

		CommandResult result = await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(SampleHost.PASSWORD), "show banner", cancellationToken: SampleHost.Ct);

		RecordedTranscript session = Assert.Single(sample.Transcripts.Sessions);
		string transcript = string.Concat(session.Entries.Select(static entry => entry.Text));
		Assert.Contains("Welcome back", transcript, StringComparison.Ordinal);
		Assert.Contains("show banner", transcript, StringComparison.Ordinal);
		Assert.DoesNotContain(SampleHost.PASSWORD, transcript, StringComparison.Ordinal);
		// The result of the command is the text of the device as it was, which is not what a sink stores.
		Assert.Contains(SampleHost.PASSWORD, result.Output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SendCommand_ThroughAKeyedDomain_GivesTheSameTranscriptSink_AndDoesNotAddItTwice()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(sample);
		_ = services.AddNetTiller(serviceKey: "lab").AddSampleParts(sample);
		using ServiceProvider provider = services.BuildServiceProvider();

		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(SampleHost.Target(), "show clock", cancellationToken: SampleHost.Ct);

		Assert.Single(sample.Transcripts.Sessions);
		Assert.Same(sample.Transcripts, Assert.Single(provider.GetServices<ISessionTranscriptSink>()));
		Assert.Same(sample.Transcripts, Assert.Single(provider.GetKeyedServices<ISessionTranscriptSink>("lab")));
	}

	[Fact]
	public async Task SendCommand_GivesTheAuditSinkOneEvent_ThatNamesTheOperationAndNotTheCommand()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		using ServiceProvider provider = SampleHost.Build(sample);

		_ = await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), "show clock", cancellationToken: SampleHost.Ct);

		AuditEvent auditEvent = Assert.Single(sample.Audit.Events);
		Assert.Equal(DeviceOperationKind.SendCommand, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.Equal(SampleNames.DEVICE_TYPE, auditEvent.DeviceType);
		Assert.Equal(SampleHost.HOST, auditEvent.Host);
		Assert.Equal(SampleHost.PORT, auditEvent.Port);
		Assert.Equal(1, auditEvent.CommandCount);
		Assert.Null(auditEvent.FailureKind);
	}

	[Fact]
	public async Task SendCommands_GivesTheAuditSinkOneEventForTheWholeCall()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00").Respond("show version", "Loopback OS 1.0");
		using ServiceProvider provider = SampleHost.Build(sample);

		_ = await SampleHost.Client(provider).SendCommandsAsync(SampleHost.Target(), ["show clock", "show version"], cancellationToken: SampleHost.Ct);

		AuditEvent auditEvent = Assert.Single(sample.Audit.Events);
		Assert.Equal(DeviceOperationKind.SendCommands, auditEvent.Kind);
		Assert.Equal(2, auditEvent.CommandCount);
	}

	[Fact]
	public async Task SendCommand_ThatFailsInsideTheOperation_GivesTheAuditSinkAnEventWithTheFailureKind()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		using ServiceProvider provider = SampleHost.Build(sample);
		CommandOptions failOnParse = new() { ParseOutput = true, ThrowOnParseError = true };

		_ = await Assert.ThrowsAsync<DeviceReadException>(async () => await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), "show clock", failOnParse, SampleHost.Ct));

		AuditEvent auditEvent = Assert.Single(sample.Audit.Events);
		Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
		Assert.NotNull(auditEvent.FailureKind);
		Assert.Equal(0, sample.Device.OpenConnections);
	}

	[Fact]
	public async Task SendCommand_WithTheSampleInTwoCredentialDomains_RegistersOneAuditSink_AndWritesOneEvent()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(sample);
		_ = services.AddNetTiller(serviceKey: "lab").AddSampleParts(sample);
		using ServiceProvider provider = services.BuildServiceProvider();

		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(SampleHost.Target(), "show clock", cancellationToken: SampleHost.Ct);

		Assert.Same(sample.Audit, Assert.Single(provider.GetServices<IAuditSink>()));
		Assert.Equal("lab", Assert.Single(sample.Audit.Events).CredentialDomain);
	}
}
