// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Core.Operations;

#pragma warning disable GBNP0003 // the scenarios drive the experimental operation runner and transcripts

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class EndpointContractScenarios
{
	private const string CORRELATION = "42";

	private const string NO_TRANSCRIPTS = "The package of the harness records no transcript of its operations.";

	// Secrets of a call, as the fields of its credentials hold them. Each is a word that nothing else holds.
	private const string TOKEN_SECRET = "token-9f41c7-fake";

	private const string CERTIFICATE_SECRET = "MIIBcertificate8d2e-fake";

	private const string KEY_SECRET = "MIIEprivatekey51aa-fake";

	private const string ENABLE_SECRET = "enable-6b0d93-fake";

	private const string ADDITIONAL_SECRET = "additional-2c77e1-fake";

	// Values that stand in the payloads under names that are redacted.
	private const string REQUEST_SECRET = "request-value-4a18-fake";

	private const string REPLY_SECRET = "reply-value-d03b-fake";

	private static async Task SecretsEverywhereAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		DeviceCredentials credentials = request.Target.Credentials! with
		{
			PrivilegedModeSecret = ENABLE_SECRET,
			Token = TOKEN_SECRET,
			ClientCertificatePem = $"-----BEGIN CERTIFICATE-----\n{CERTIFICATE_SECRET}\n-----END CERTIFICATE-----",
			ClientCertificateKeyPem = $"-----BEGIN PRIVATE KEY-----\n{KEY_SECRET}\n-----END PRIVATE KEY-----",
			Additional = new Dictionary<string, string> { ["community"] = ADDITIONAL_SECRET },
		};
		request = request with
		{
			Target = request.Target with { Credentials = credentials },
			Descriptor = DescriptorOf(request.Descriptor, payloadRedaction: true, TransportSecretKinds.Password | TransportSecretKinds.Token | TransportSecretKinds.ClientCertificate),
		};

		string?[] ownSecrets =
		[
			credentials.Password, ENABLE_SECRET, TOKEN_SECRET, CERTIFICATE_SECRET, KEY_SECRET, ADDITIONAL_SECRET,
		];
		string[] hidden = [.. ownSecrets.OfType<string>(), REQUEST_SECRET, REPLY_SECRET];
		string echoed = string.Join(' ', ownSecrets.OfType<string>());

		// The work sends and receives the values and then fails with a message that repeats the secrets of the call, as a package that quotes the device can.
		DeviceReadException failure = new($"failure-fake {echoed}");
		_ = await ContractCheck.ThrowsAsync<DeviceReadException>(
			() => harness.FailClosedRunner.RunAsync<string>(
				request,
				harness.WriteSpec,
				(scope, _) =>
				{
					scope.Transcript.Record(TranscriptDirection.Write, new OperationPayload(PayloadFormat.Json, $"{{\"password\":\"{REQUEST_SECRET}\",\"note\":\"{JsonEncodedText.Encode(echoed)}\"}}"), TOKEN_SECRET);
					scope.Transcript.Record(TranscriptDirection.Read, new OperationPayload(PayloadFormat.Xml, $"<reply><secret>{REPLY_SECRET}</secret><note>{echoed}</note></reply>"), CORRELATION);
					scope.Transcript.Record(TranscriptDirection.Read, new OperationPayload(PayloadFormat.Text, echoed));
					throw failure;
				},
				cancellationToken).AsTask(),
			"The failing operation").ConfigureAwait(false);
		ContractCheck.True(harness.Sinks.AuditEvents.Count > 0, "Nothing was audited.");

		// The same message fails a connect step, in a one-shot operation and in a connection test.
		DeviceEndpointRequest unreachable = request with { Reuse = false, Connect = (_, _) => throw new DeviceConnectionException($"failure-fake {echoed}") };
		_ = await ContractCheck.ThrowsAsync<DeviceConnectionException>(
			() => RunAsync(harness, harness.FailClosedRunner, harness.ReadSpec, cancellationToken, unreachable), "The operation that cannot connect").ConfigureAwait(false);
		DeviceProbeResult probe = await ContractCheck.CompletesWithinAsync(
			harness.Runner.ProbeAsync(unreachable, cancellationToken).AsTask(), _bound, "The connection test", cancellationToken).ConfigureAwait(false);

		harness.Sinks.PolicyVerdict = RecordingVerdict.Deny;
		Exception refusal = await ContractCheck.ThrowsAnyAsync(() => RunAsync(harness, harness.Runner, harness.ReadSpec, cancellationToken, request), "The refused operation").ConfigureAwait(false);

		List<string?> written = [refusal.ToString(), probe.Error];
		foreach (AuditEvent auditEvent in harness.Sinks.AuditEvents)
		{
			written.AddRange(
			[
				auditEvent.Host, auditEvent.DeviceType, auditEvent.Identity, auditEvent.CredentialDomain, auditEvent.TransportName, auditEvent.Protocol, auditEvent.OperationName, auditEvent.Actor, auditEvent.ReasonCode,
			]);
		}

		foreach (TranscriptEntry entry in harness.Sinks.TranscriptEntries)
		{
			written.AddRange([entry.Text, entry.Correlation, entry.Operation]);
		}

		written.AddRange(harness.Sinks.LogEntries.Select(static entry => entry.Text));
		written.AddRange(harness.Sinks.Activities.SelectMany(static activity => activity.Tags.Values).Select(static value => value?.ToString()));
		written.AddRange(harness.Sinks.Measurements.SelectMany(static measurement => measurement.Tags.Values).Select(static value => value?.ToString()));

		ContractCheck.True(!harness.Capabilities.RecordsTranscripts || harness.Sinks.TranscriptEntries.Count > 0, "Nothing was recorded in the transcript.");
		ContractCheck.False(
			hidden.Any(secret => written.Any(text => text?.Contains(secret, StringComparison.Ordinal) == true)),
			"An audit event, a transcript entry, a log entry, a span attribute, a metric tag, the error of a connection test or the message of a refusal holds a secret.");
	}

	private static async Task RedactedOutputRefusesAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		DeviceEndpointRequest without = request with { Descriptor = DescriptorOf(request.Descriptor, payloadRedaction: false) };

		_ = await ContractCheck.ThrowsAsync<DeviceUnsupportedException>(
			() => RunAsync(harness, harness.RunnerWithRedactedOutput, harness.ReadSpec, cancellationToken, without), "The endpoint without payload redaction").ConfigureAwait(false);
		ContractCheck.Equal(0, harness.Device.ConnectionsOpened, "The connections opened for an endpoint that is refused");
		ContractCheck.Equal(0L, harness.Device.BytesReceived, "The bytes sent to an endpoint that is refused");

		DeviceEndpointRequest with = request with { Descriptor = DescriptorOf(request.Descriptor, payloadRedaction: true) };
		_ = await RunAsync(harness, harness.RunnerWithRedactedOutput, harness.ReadSpec, cancellationToken, with).ConfigureAwait(false);
	}

	private static async Task TranscriptAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.RecordsTranscripts, NO_TRANSCRIPTS);
		await RecordMessagesAsync(harness, payloadRedaction: true, cancellationToken).ConfigureAwait(false);

		TranscriptSessionInfo session = SessionOf(harness);
		List<TranscriptEntry> entries = MessagesOf(harness);
		ContractCheck.Equal(TranscriptKind.Rpc, session.Kind, "The kind of the transcript");
		ContractCheck.Equal(2, entries.Count, "The entries of the transcript");
		AssertEnvelopes(harness, entries);
		string bodies = string.Join('\n', entries.Select(static entry => entry.Text));
		ContractCheck.True(entries.All(static entry => entry.Text!.Contains("kept-fake", StringComparison.Ordinal)), "A body does not keep what is not redacted.");
		ContractCheck.False(bodies.Contains(REQUEST_SECRET, StringComparison.Ordinal), "The body of the request holds a redacted value.");
		ContractCheck.False(bodies.Contains(REPLY_SECRET, StringComparison.Ordinal), "The body of the reply holds a redacted value.");

		// The entries as a file sink stores them and a reader gives them back.
		DirectoryInfo directory = Directory.CreateTempSubdirectory("nettiller-contract-");
		try
		{
			FileSessionTranscriptSink files = new(new SessionTranscriptFileOptions { Directory = directory.FullName });
			ISessionTranscript transcript = await files.OpenAsync(session, cancellationToken).ConfigureAwait(false);
			await using (transcript.ConfigureAwait(false))
			{
				foreach (TranscriptEntry entry in entries)
				{
					await transcript.AppendAsync(entry, cancellationToken).ConfigureAwait(false);
				}
			}

			SessionRecording recording = await TranscriptReader.ReadSessionAsync(directory.FullName, session.SessionId, cancellationToken).ConfigureAwait(false);
			string header = (await File.ReadAllTextAsync(directory.GetFiles()[0].FullName, cancellationToken).ConfigureAwait(false)).Split('\n')[0];

			ContractCheck.True(header.Contains(TranscriptReader.SCHEMA_V2, StringComparison.Ordinal), "The file is not of the schema of typed messages.");
			ContractCheck.Equal(TranscriptKind.Rpc, recording.Session.Kind, "The kind that is read back");
			ContractCheck.True(
				recording.Entries.Select(static entry => (entry.Direction, entry.Text, entry.Correlation, entry.Operation))
					.SequenceEqual(entries.Select(static entry => (entry.Direction, entry.Text, entry.Correlation, entry.Operation))),
				"The entries that are read back are not the ones that were recorded.");
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	private static async Task EnvelopeOnlyAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.RecordsTranscripts, NO_TRANSCRIPTS);
		(string Request, string Reply) = await RecordMessagesAsync(harness, payloadRedaction: false, cancellationToken).ConfigureAwait(false);

		List<TranscriptEntry> entries = MessagesOf(harness);
		ContractCheck.Equal(2, entries.Count, "The entries of the transcript");
		ContractCheck.EqualText(OperationPayload.Withheld(Encoding.UTF8.GetByteCount(Request)).Content, entries[0].Text!, "the entry of the request");
		ContractCheck.EqualText(OperationPayload.Withheld(Encoding.UTF8.GetByteCount(Reply)).Content, entries[1].Text!, "the entry of the reply");
		AssertEnvelopes(harness, entries);
	}

	// Runs one read that records a request and its reply.
	private static async Task<(string Request, string Reply)> RecordMessagesAsync(IEndpointContractHarness harness, bool payloadRedaction, CancellationToken cancellationToken)
	{
		string sent = $"{{\"password\":\"{REQUEST_SECRET}\",\"name\":\"kept-fake\"}}";
		string received = $"<reply><secret>{REPLY_SECRET}</secret><name>kept-fake</name></reply>";
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		request = request with { Descriptor = DescriptorOf(request.Descriptor, payloadRedaction) };

		_ = await ContractCheck.CompletesWithinAsync(
			harness.Runner.RunAsync(
				request,
				harness.ReadSpec,
				(scope, _) =>
				{
					scope.Transcript.Record(TranscriptDirection.Write, new OperationPayload(PayloadFormat.Json, sent), CORRELATION);
					scope.Transcript.Record(TranscriptDirection.Read, new OperationPayload(PayloadFormat.Xml, received), CORRELATION);
					return ValueTask.FromResult(string.Empty);
				},
				cancellationToken).AsTask(),
			_bound,
			"The operation",
			cancellationToken).ConfigureAwait(false);
		return (sent, received);
	}

	// The entries of the messages: the recorder closes a transcript with an entry of its own.
	private static List<TranscriptEntry> MessagesOf(IEndpointContractHarness harness) =>
		[.. harness.Sinks.TranscriptEntries.Where(static entry => entry.Direction is TranscriptDirection.Write or TranscriptDirection.Read)];

	private static void AssertEnvelopes(IEndpointContractHarness harness, List<TranscriptEntry> entries) =>
		ContractCheck.True(
			entries.Select(static entry => (entry.Correlation, entry.Operation)).SequenceEqual(Enumerable.Repeat<(string?, string?)>((CORRELATION, harness.ReadSpec.Name), entries.Count)),
			"An entry does not carry the correlation and the operation name.");

	private static TranscriptSessionInfo SessionOf(IEndpointContractHarness harness)
	{
		ContractCheck.Equal(1, harness.Sinks.TranscriptSessions.Count, "The transcripts opened");
		return harness.Sinks.TranscriptSessions[0];
	}

	// The descriptor of the harness with another answer to whether the protocol redacts its payloads.
	private static DeviceEndpointDescriptor DescriptorOf(
		DeviceEndpointDescriptor descriptor, bool payloadRedaction, TransportSecretKinds? acceptedSecrets = null, bool? guardEveryOperation = null, string? key = null) => new()
		{
			Key = key ?? descriptor.Key,
			DefaultPort = descriptor.DefaultPort,
			Carrier = descriptor.Carrier,
			CarrierService = descriptor.CarrierService,
			NetworkTransport = descriptor.NetworkTransport,
			RequiresUsername = descriptor.RequiresUsername,
			AcceptedSecrets = acceptedSecrets ?? descriptor.AcceptedSecrets,
			LeaseGroup = descriptor.LeaseGroup,
			DefaultCapacity = descriptor.DefaultCapacity,
			GuardEveryOperation = guardEveryOperation ?? descriptor.GuardEveryOperation,
			SupportsDeviceDetection = descriptor.SupportsDeviceDetection,
			PayloadRedaction = payloadRedaction,
			TelemetryName = descriptor.TelemetryName,
			DangerousOperations = descriptor.DangerousOperations,
		};
}
