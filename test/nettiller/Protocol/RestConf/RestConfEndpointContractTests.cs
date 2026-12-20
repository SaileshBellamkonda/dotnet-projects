// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The endpoint contract for RESTCONF. The scenarios that do not apply are skipped with their reason and are
/// pinned by <see cref="RestConfHarnessCapabilityTests"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The base class disposes the harness of each scenario.")]
public sealed class RestConfEndpointContractTests : EndpointContractTests
{
	private const string HOST = "device.invalid";

	private const string DATA_PATH = "ietf-interfaces:interfaces";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	protected override ValueTask<IEndpointContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IEndpointContractHarness>(new RestConfContractHarness());

	/// <summary>
	/// Verifies that a connect that fails gives the slot of the device back, for each kind of call of the client that connects. No scenario of the contract connects again after a failed connect.
	/// </summary>
	/// <param name="call">The call that fails.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("open")]
	[InlineData("probe")]
	[InlineData("get")]
	public async Task AFailedConnect_GivesTheSlotBack(string call)
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		await using RestConfContractHarness harness = new();
		DeviceTarget device = harness.Target(HOST);

		// The same device key, so the same slot, and a host that no connection can be made to.
		DeviceTarget unreachable = device with { Host = "not a host" };

		switch (call)
		{
			case "open":
				_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => harness.Client.OpenAsync(unreachable, token));
				break;
			case "probe":
				Assert.False((await harness.Client.ProbeAsync(unreachable, token)).Connected);
				break;
			default:
				_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => harness.Client.GetAsync(unreachable, new() { Path = "ietf-interfaces:interfaces" }, token));
				break;
		}

		await using DeviceEndpointLease lease = await harness.Client.OpenAsync(device, token);
		Assert.Equal(HOST, lease.Endpoint.Host);
	}

	// The scenarios below run work of their own, which proves the runner of Core on the request of the client. Each then asks the same of the calls of the client.

	/// <inheritdoc/>
	public override async Task Failure_Classification_MatchesTheKindsOfTheException()
	{
		await base.Failure_Classification_MatchesTheKindsOfTheException();
		await using RestConfContractHarness harness = new();

		foreach ((bool write, int status, string? tag, NetTillerFailureKind kind) in new (bool, int, string?, NetTillerFailureKind)[]
		{
			(false, 302, null, NetTillerFailureKind.ProtocolError),
			(true, 400, null, NetTillerFailureKind.ConfigRejected),
			(false, 401, null, NetTillerFailureKind.AuthenticationFailed),
			(true, 403, null, NetTillerFailureKind.AuthorizationDenied),
			(true, 409, "in-use", NetTillerFailureKind.DeviceBusy),
			(true, 412, null, NetTillerFailureKind.ConfigRejected),
			(false, 413, null, NetTillerFailureKind.OutputLimitExceeded),
			(true, 415, null, NetTillerFailureKind.Unsupported),
			(false, 500, null, NetTillerFailureKind.Unknown),
			(true, 503, null, NetTillerFailureKind.DeviceBusy),
		})
		{
			harness.Server.Faults.Add(RestConfFault.Status(status, tag));

			NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => write ? PutAsync(harness) : GetAsync(harness));

			AuditEvent audited = harness.Sinks.AuditEvents[^1];
			Assert.Equal((status, kind, AuditOutcome.Failed, kind), (status, failure.FailureKind, audited.Outcome, audited.FailureKind));
		}
	}

	/// <inheritdoc/>
	public override async Task FailureAfterTheFirstWriteByte_HasUnknownImpact()
	{
		await base.FailureAfterTheFirstWriteByte_HasUnknownImpact();
		await using RestConfContractHarness harness = new();
		RestConfClient client = harness.Client;
		DeviceTarget target = harness.Target(HOST);

		// A 503 says that nothing is known to have changed, unless the client noted that it had sent a write.
		foreach (Func<Task> write in new Func<Task>[]
		{
			() => PutAsync(harness),
			() => client.DeleteAsync(target, new() { Path = DATA_PATH }, Token),
			() => client.PatchEditsAsync(target, new() { Path = DATA_PATH, Edits = [new() { EditId = "a", Operation = RestConfEditOperation.Delete, Target = "/interface=eth0" }] }, Token),
			() => client.InvokeOperationAsync(target, new() { Path = "example-ops:reboot" }, Token),
		})
		{
			harness.Server.Faults.Add(RestConfFault.Status(503));

			NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(write);

			Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		}

		harness.Server.Faults.Add(RestConfFault.Status(503));
		Assert.Equal(DeviceStateImpact.None, (await Assert.ThrowsAnyAsync<NetTillerException>(() => GetAsync(harness))).DeviceStateImpact);
	}

	/// <inheritdoc/>
	public override async Task AuthorizationDenied_DoesNotCountTowardLockout()
	{
		await base.AuthorizationDenied_DoesNotCountTowardLockout();
		await using RestConfContractHarness harness = new();

		foreach (bool write in (bool[])[false, true])
		{
			harness.Server.Faults.Add(RestConfFault.Status(403));
			_ = await Assert.ThrowsAsync<DeviceAuthorizationException>(() => write ? PutAsync(harness) : GetAsync(harness));
		}

		Assert.NotEmpty(harness.Sinks.GuardOutcomes);
		Assert.DoesNotContain(harness.Sinks.GuardOutcomes, static outcome => outcome.IsDeviceRefusal || outcome.FailureKind == NetTillerFailureKind.AuthenticationFailed);

		// A 401 is what counts, so the guard does hear of a request of the client.
		harness.Server.Faults.Add(RestConfFault.Status(401));
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => GetAsync(harness));
		Assert.Contains(harness.Sinks.GuardOutcomes, static outcome => outcome.IsDeviceRefusal && outcome.FailureKind == NetTillerFailureKind.AuthenticationFailed);
	}

	/// <inheritdoc/>
	public override async Task Secrets_NeverAppearInAnySink()
	{
		await base.Secrets_NeverAppearInAnySink();
		foreach (RestConfAuthenticationMode mode in (RestConfAuthenticationMode[])[RestConfAuthenticationMode.Basic, RestConfAuthenticationMode.Bearer, RestConfAuthenticationMode.Certificate])
		{
			await AssertNoSecretOfTheClientAsync(mode);
		}
	}

	/// <inheritdoc/>
	public override async Task Span_HasTheCatalogAttributes_AndOnlyTheirClosedValues()
	{
		await base.Span_HasTheCatalogAttributes_AndOnlyTheirClosedValues();
		await using RestConfContractHarness harness = new();

		// A call of the client, whose span names the protocol by its key and the transport as TCP, and whose failure has an error type of the closed set (Core classifies the status; the package adds no value of its own).
		// The listener of the spans is shared by the tests that run at the same time, so the spans are told apart by a host of their own.
		string host = $"span-{Guid.NewGuid():N}.invalid";
		DeviceTarget target = harness.Target(host);
		_ = await GetAsync(harness, target);
		harness.Server.Faults.Add(RestConfFault.Status(403));
		_ = await Assert.ThrowsAsync<DeviceAuthorizationException>(() => GetAsync(harness, target));
		harness.Server.Faults.Add(RestConfFault.ConnectionFailure);
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => GetAsync(harness, target));

		RecordedActivity[] spans =
		[
			.. harness.Sinks.Activities.Where(activity => activity.Name == NetTillerTelemetryNames.SPAN_OPERATION && Equals(activity.Tags.GetValueOrDefault(NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS), host)),
		];
		string[] closedErrorTypes = [.. typeof(NetTillerTelemetryNames).GetFields(BindingFlags.Public | BindingFlags.Static).Where(static field => field.Name.StartsWith("ERROR_TYPE_", StringComparison.Ordinal)).Select(static field => (string)field.GetRawConstantValue()!)];
		Assert.Equal(3, spans.Length);
		Assert.All(spans, span =>
		{
			Assert.Equal(RestConfOptions.PROTOCOL_KEY, span.Tags[NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME]);
			Assert.Equal(NetTillerTelemetryNames.NETWORK_TRANSPORT_TCP, span.Tags[NetTillerTelemetryNames.ATTRIBUTE_NETWORK_TRANSPORT]);
		});

		string?[] errorTypes = [.. spans.Select(static span => span.Tags.GetValueOrDefault(NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE) as string)];
		Assert.Null(errorTypes[0]);
		Assert.Equal(NetTillerTelemetryNames.ERROR_TYPE_AUTHORIZATION_DENIED, errorTypes[1]);
		Assert.Contains(errorTypes[2], closedErrorTypes);
	}

	/// <inheritdoc/>
	public override async Task Metrics_UseOnlyCatalogTags()
	{
		await base.Metrics_UseOnlyCatalogTags();
		await using RestConfContractHarness harness = new();

		_ = await GetAsync(harness);
		harness.Server.Faults.Add(RestConfFault.Status(500));
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => GetAsync(harness));

		// The measurements that carry the protocol say that it is RESTCONF, and the call of the client made some.
		string?[] protocols = [.. harness.Sinks.Measurements.Select(static measurement => measurement.Tags.GetValueOrDefault(NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME) as string).Where(static name => name is not null)];
		Assert.NotEmpty(protocols);
		Assert.All(protocols, static name => Assert.Equal(RestConfOptions.PROTOCOL_KEY, name));
	}

	/// <inheritdoc/>
	public override async Task Operation_FeedsHealthCounters()
	{
		await base.Operation_FeedsHealthCounters();
		await using RestConfContractHarness harness = new();

		// One success and one failure that the device caused, under the key of the protocol.
		_ = await GetAsync(harness);
		harness.Server.Faults.Add(RestConfFault.Status(500));
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => GetAsync(harness));

		ProtocolHealth health = harness.Health.GetSnapshot().ByProtocol[RestConfOptions.PROTOCOL_KEY];
		Assert.Equal((2L, 1L), (health.Operations, health.Failures));
		Assert.NotNull(health.LastSuccess);
		Assert.NotNull(health.LastFailure);
	}

	/// <inheritdoc/>
	public override async Task Transcript_RecordsRpcKindSchema2_WithCorrelation_AndRedactedBodies()
	{
		await base.Transcript_RecordsRpcKindSchema2_WithCorrelation_AndRedactedBodies();
		await using RestConfContractHarness harness = new();

		// The messages are those that the client wrote for its own calls, not a payload that a scenario hands to the transcript.
		_ = await PutAsync(harness, content: """{"ietf-interfaces:interfaces":{"password":"canary-transcript-leaf","name":"kept-name"}}""");

		TranscriptSessionInfo session = Assert.Single(harness.Sinks.TranscriptSessions);
		TranscriptEntry[] entries = [.. harness.Sinks.TranscriptEntries.Where(static entry => entry.Direction is TranscriptDirection.Write or TranscriptDirection.Read)];
		Assert.Equal(TranscriptKind.Rpc, session.Kind);
		Assert.Equal(2, entries.Length);
		Assert.All(entries, entry => Assert.Equal(("restconf.put", entries[0].Correlation), (entry.Operation, entry.Correlation)));
		Assert.False(string.IsNullOrEmpty(entries[0].Correlation));
		Assert.Contains("kept-name", entries[0].Text, StringComparison.Ordinal);
		Assert.Contains(SecretMasker.MASK, entries[0].Text, StringComparison.Ordinal);
		Assert.All(harness.Sinks.TranscriptEntries, static entry => Assert.DoesNotContain("canary-transcript-leaf", entry.Text, StringComparison.Ordinal));

		// The entries as a file sink stores them and a reader gives them back: typed messages, in the second schema.
		DirectoryInfo directory = Directory.CreateTempSubdirectory("restconf-contract-");
		try
		{
			FileSessionTranscriptSink files = new(new SessionTranscriptFileOptions { Directory = directory.FullName });
			ISessionTranscript transcript = await files.OpenAsync(session, Token);
			await using (transcript)
			{
				foreach (TranscriptEntry entry in entries)
				{
					await transcript.AppendAsync(entry, Token);
				}
			}

			SessionRecording recording = await TranscriptReader.ReadSessionAsync(directory.FullName, session.SessionId, Token);
			string header = (await File.ReadAllTextAsync(directory.GetFiles()[0].FullName, Token)).Split('\n')[0];
			Assert.Contains(TranscriptReader.SCHEMA_V2, header, StringComparison.Ordinal);
			Assert.Equal(entries.Select(static entry => (entry.Direction, entry.Text, entry.Correlation, entry.Operation)), recording.Entries.Select(static entry => (entry.Direction, entry.Text, entry.Correlation, entry.Operation)));
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	/// <inheritdoc/>
	public override async Task Transcript_WithoutRedaction_RecordsEnvelopeOnly()
	{
		await base.Transcript_WithoutRedaction_RecordsEnvelopeOnly();
		await using RestConfContractHarness harness = new();

		// The read of the client, run for an endpoint whose descriptor says that the payloads are not redacted: the operation runner then keeps the length of each message and nothing else.
		(DeviceOperationSpec spec, Func<DeviceOperationScope, CancellationToken, ValueTask<RestConfResponse>> work) = harness.Client.PrepareGet(new() { Path = DATA_PATH });
		DeviceEndpointRequest request = harness.Client.CreateEndpointRequest(harness.Target(HOST));
		DeviceEndpointDescriptor own = request.Descriptor;
		DeviceEndpointDescriptor plain = new()
		{
			Key = own.Key,
			DefaultPort = own.DefaultPort,
			Carrier = own.Carrier,
			NetworkTransport = own.NetworkTransport,
			AcceptedSecrets = own.AcceptedSecrets,
			DefaultCapacity = own.DefaultCapacity,
			GuardEveryOperation = own.GuardEveryOperation,
			SupportsDeviceDetection = own.SupportsDeviceDetection,
			PayloadRedaction = false,
		};

		_ = await harness.ClientRunner.RunAsync(request with { Descriptor = plain }, spec, work, Token);

		TranscriptEntry[] entries = [.. harness.Sinks.TranscriptEntries.Where(static entry => entry.Direction is TranscriptDirection.Write or TranscriptDirection.Read)];
		Assert.Equal(2, entries.Length);
		string asked = $"GET /restconf/data/{DATA_PATH}\nAccept: application/yang-data+json, application/yang-data+xml;q=0.9";
		Assert.Equal(OperationPayload.Withheld(Encoding.UTF8.GetByteCount(asked)).Content, entries[0].Text);
		Assert.Matches(@"^\[payload withheld: \d+ bytes\]$", entries[1].Text);
		Assert.All(entries, entry => Assert.Equal(("restconf.get", entries[0].Correlation), (entry.Operation, entry.Correlation)));
	}

	private static Task<RestConfResponse> GetAsync(RestConfContractHarness harness, DeviceTarget? target = null) =>
		harness.Client.GetAsync(target ?? harness.Target(HOST), new() { Path = DATA_PATH }, Token);

	private static Task<RestConfResponse> PutAsync(RestConfContractHarness harness, DeviceTarget? target = null, string content = """{"ietf-interfaces:interfaces":{}}""", bool dryRun = false) =>
		harness.Client.PutAsync(target ?? harness.Target(HOST), new() { Path = DATA_PATH, Body = new() { Encoding = RestConfEncoding.Json, Content = content }, DryRun = dryRun }, Token);

	// The calls of the client with every kind of credential and a secret leaf, against a device that repeats all of them.
	private static async Task AssertNoSecretOfTheClientAsync(RestConfAuthenticationMode mode)
	{
		const string PRIVILEGED = "privileged-canary-secret";
		const string BEARER = "token-canary-secret";
		const string LEAF = "leaf-canary-value";

		await using RestConfContractHarness harness = new(options => options.AuthenticationMode = mode);
		using TestCertificates certificates = new();
		X509Certificate2 certificate = certificates.Client("netops");
		DeviceTarget plain = harness.Target(HOST);
		DeviceCredentials credentials = plain.Credentials! with
		{
			PrivilegedModeSecret = PRIVILEGED,
			Token = BEARER,
			ClientCertificatePem = certificate.ExportCertificatePem(),
			ClientCertificateKeyPem = TestCertificates.KeyPem(certificate),
		};
		DeviceTarget target = plain with { Credentials = credentials };

		string basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.Username}:{credentials.Password}"));

		// A line of each PEM text is enough to tell that it got out.
		string[] secrets =
		[
			credentials.Password!, basic, BEARER, PRIVILEGED, LEAF, credentials.ClientCertificatePem!.Split('\n')[1].Trim(), credentials.ClientCertificateKeyPem!.Split('\n')[1].Trim(),
		];

		// A read holds no leaf, so the client cannot know one that the device repeats to it.
		string[] held = [.. secrets.Where(static secret => secret != LEAF)];
		string content = $$"""{"ietf-interfaces:interfaces":{"password":"{{LEAF}}"} }""";

		_ = await PutAsync(harness, target, content);
		_ = await PutAsync(harness, target, content, dryRun: true);

		harness.Server.Faults.Add(RestConfFault.ErrorBody(400, Echo(secrets)));
		NetTillerException refused = await Assert.ThrowsAnyAsync<NetTillerException>(() => PutAsync(harness, target, content));

		harness.Server.Faults.Add(RestConfFault.ErrorBody(401, Echo(held)));
		NetTillerException unauthenticated = await Assert.ThrowsAnyAsync<NetTillerException>(() => GetAsync(harness, target));

		harness.Server.Faults.Add(RestConfFault.ErrorBody(401, Echo(held)));
		DeviceProbeResult probe = await harness.Client.ProbeAsync(target, Token);
		Assert.False(probe.Connected);

		List<string?> written = [probe.Error];
		foreach ((NetTillerException failure, int echoed) in (ValueTuple<NetTillerException, int>[])[(refused, secrets.Length), (unauthenticated, held.Length)])
		{
			IReadOnlyList<RestConfError> kept = failure.GetRestConfErrors();
			Assert.Equal(echoed, kept.Count);
			written.AddRange([failure.ToString(), .. kept.SelectMany(static error => new[] { error.Path, error.Message })]);
		}

		foreach (AuditEvent audited in harness.Sinks.AuditEvents)
		{
			written.AddRange(
			[
				audited.Host, audited.DeviceType, audited.Identity, audited.CredentialDomain, audited.TransportName, audited.Protocol, audited.OperationName, audited.Actor, audited.ReasonCode,
			]);
		}

		written.AddRange(harness.Sinks.TranscriptEntries.SelectMany(static entry => new[] { entry.Text, entry.Correlation, entry.Operation }));
		written.AddRange(harness.Sinks.LogEntries.Select(static entry => entry.Text));
		written.AddRange(harness.Sinks.Activities.SelectMany(static activity => activity.Tags.Values).Select(static value => value?.ToString()));
		written.AddRange(harness.Sinks.Measurements.SelectMany(static measurement => measurement.Tags.Values).Select(static value => value?.ToString()));
		written.AddRange(harness.Sinks.PolicyCalls.SelectMany(static call => call.Texts));
		written.AddRange(harness.Sinks.GateCalls.SelectMany(static call => call.Writes).Select(static write => write.Text));

		Assert.NotEmpty(harness.Sinks.AuditEvents);
		Assert.NotEmpty(harness.Sinks.PolicyCalls);
		foreach (string secret in secrets)
		{
			Assert.DoesNotContain(written, text => text?.Contains(secret, StringComparison.Ordinal) == true);
		}
	}

	// The errors body of a device that repeats each value in a path and in a message.
	private static string Echo(string[] values) => new JsonObject
	{
		["ietf-restconf:errors"] = new JsonObject
		{
			["error"] = new JsonArray([.. values.Select(static value => new JsonObject
			{
				["error-type"] = "application",
				["error-tag"] = "invalid-value",
				["error-path"] = $"/ex:a[k='{value}']",
				["error-message"] = $"refused {value}",
			})]),
		},
	}.ToJsonString();
}
