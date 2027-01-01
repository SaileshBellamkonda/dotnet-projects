// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests serve the experimental endpoint contract

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

using GoldBull.NetTiller.Core.Telemetry;
using GoldBull.NetTiller.Protocol.Snmp.Codec;
using GoldBull.NetTiller.Protocol.Snmp.Loopback;
using GoldBull.NetTiller.Protocol.Snmp.Transport;

using static GoldBull.NetTiller.Protocol.Snmp.Security.UsmCredentialTests;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>
/// Runs operations through the real runner, as a client does, with a secret of its own in each place, and reads every sink for them. The connect step and the work stand for the client of the package.
/// </summary>
public sealed class SecretCanaryTests : IAsyncDisposable
{
	private const string DESCRIPTION = "1.3.6.1.2.1.1.1.0";

	private const string HOST = "agent.test";

	private static readonly TimeSpan _patient = TimeSpan.FromSeconds(10);

	private static readonly TimeSpan _impatient = TimeSpan.FromSeconds(1);

	private readonly RecordingSinks _sinks = new();

	private readonly ConcurrentQueue<string> _spans = new();

	private readonly ActivityListener _listener;

	private readonly SnmpV3Agent _engine;

	private readonly LoopbackSnmpAgent _userAgent;

	private readonly LoopbackSnmpAgent _communityAgent;

	private readonly UsmKeyCache _keys = new();

	private readonly ServiceProvider _services;

	public SecretCanaryTests()
	{
		SnmpAgentTable variables = new(COMMUNITY);
		variables.Add(DESCRIPTION, MiniBer.OctetString("agent"u8));
		_engine = new SnmpV3Agent(variables, TimeProvider.System);
		_engine.AddUser("tester", AgentAuthProtocol.Sha256, AUTH, AgentPrivProtocol.Aes128, PRIV);
		_userAgent = new LoopbackSnmpAgent(_engine.Answer);
		_communityAgent = new LoopbackSnmpAgent(variables.Answer);

		// The sinks keep the tags of a span; its events and status can carry the text of a failure too.
		_listener = new ActivityListener
		{
			ShouldListenTo = static source => source.Name == NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME,
			Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = activity => _spans.Enqueue(string.Join(
				' ',
				[
					activity.DisplayName,
					activity.StatusDescription,
					.. activity.TagObjects.Select(static tag => $"{tag.Key}={tag.Value}"),
					.. activity.Events.SelectMany(static happened => happened.Tags).Select(static tag => $"{tag.Key}={tag.Value}"),
				])),
		};
		ActivitySource.AddActivityListener(_listener);

		ServiceCollection services = [];
		_ = services.AddSingleton(_sinks.Audit);
		_ = services.AddSingleton(_sinks.Guard);
		_ = services.AddSingleton(_sinks.Transcripts);
		_ = services.AddSingleton<ILoggerFactory>(_ => new Loggers(_sinks.Logging));
		_ = services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseSnmpProtocol();
		_services = services.BuildServiceProvider();
	}

	public async ValueTask DisposeAsync()
	{
		await _services.DisposeAsync();
		await _userAgent.DisposeAsync();
		await _communityAgent.DisposeAsync();
		_keys.Dispose();
		_listener.Dispose();
		_sinks.Dispose();
	}

	private static SnmpPdu Request() => new(SnmpPduType.GetRequest, 0, 0, 0, [new SnmpVarBind(new SnmpOid(DESCRIPTION), SnmpValue.Null)]);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection owns them, and the lease disposes it.")]
	private Connection OpenUser(DeviceCredentials credentials, TimeSpan attempt)
	{
		UsmUser user = SnmpUsmCredentials.From(credentials, new SnmpOptions());
		UdpSnmpExchange exchange = new(_userAgent.EndPoint, attempt, new SnmpLimits(), TimeProvider.System, TestContext.Current.CancellationToken);
		UsmSession session = new(exchange, user, new SnmpOptions(), new SnmpLimits(), _keys, UsmAlgorithmProvider.Instance, TimeProvider.System);
		return new Connection(exchange, cancellationToken => session.SendAsync(Request(), 0, cancellationToken), session);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection owns the exchange, and the lease disposes it.")]
	private Connection OpenCommunity(SnmpVersion version, DeviceCredentials credentials, TimeSpan attempt)
	{
		byte[] community = Encoding.UTF8.GetBytes(credentials.Password!); // every credential of these tests has one
		UdpSnmpExchange exchange = new(_communityAgent.EndPoint, attempt, new SnmpLimits(), TimeProvider.System, TestContext.Current.CancellationToken);
		return new Connection(exchange, async cancellationToken =>
		{
			SnmpLimits limits = new();
			SnmpMessage? answer = null;
			_ = await exchange.ExchangeAsync(
				id => new SnmpMessage(version, community, Request() with { RequestId = id }).Encode(limits),
				(datagram, ids) =>
				{
					SnmpMessage message = SnmpMessage.Decode(datagram, limits);
					if (!ids.Contains(message.Pdu.RequestId))
					{
						return false;
					}

					answer = message;
					return true;
				},
				0,
				cancellationToken);
			return answer!.Pdu; // the exchange returns only what the matcher took
		});
	}

	// One read through the runner, which writes what it asked and got to the transcript as a client does.
	private async Task<string> RunAsync(DeviceCredentials credentials, Func<DeviceCredentials, Connection> open, CancellationToken cancellationToken)
	{
		DeviceEndpointRequest request = new()
		{
			Target = new DeviceTarget(HOST, 161, Credentials: credentials, DeviceKey: HOST),
			Descriptor = _services.GetRequiredService<IDeviceEndpointRegistry>().Descriptors.Single(),
			Connect = (context, _) => ValueTask.FromResult(new DeviceEndpointConnection(open(context.Credentials), new DeviceEndpointInfo())),
		};
		DeviceOperationSpec spec = new() { Name = "snmp.get", Access = DeviceOperationAccess.Read, Summary = $"snmp get {DESCRIPTION}" };

		DeviceOperationOutcome<string> outcome = await _services.GetRequiredService<IDeviceOperationRunner>().RunAsync(
			request,
			spec,
			static async (scope, token) =>
			{
				scope.Transcript.Record(TranscriptDirection.Write, new OperationPayload(PayloadFormat.Text, $"get {DESCRIPTION}"));
				SnmpPdu response = await scope.Connection<Connection>().GetAsync(token);
				return response.VarBinds[0].Value!.Text; // the agent answers the one variable asked for
			},
			cancellationToken);
		return outcome.Value!; // a read is executed
	}

	private IEnumerable<string> Recorded() =>
	[
		.. _sinks.AuditEvents.Select(static entry => JsonSerializer.Serialize(entry)),
		.. _sinks.TranscriptEntries.Select(static entry => entry.Text ?? string.Empty),
		.. _sinks.TranscriptSessions.Select(static session => JsonSerializer.Serialize(session)),
		.. _sinks.LogEntries.Select(static entry => entry.Text),
		.. _sinks.Activities.SelectMany(static activity => activity.Tags).Select(static tag => $"{tag.Key}={tag.Value}"),
		.. _sinks.Measurements.SelectMany(static measurement => measurement.Tags).Select(static tag => $"{tag.Key}={tag.Value}"),
		.. _sinks.GuardCalls.Select(static attempt => $"{attempt.CredentialFingerprint} {attempt.Protocol}"),
		.. _spans,
	];

	// Every form a secret or a key of it is likely to be written in.
	private List<string> Forms()
	{
		List<byte[]> octets = [];
		foreach (string secret in (string[])[COMMUNITY, AUTH, PRIV])
		{
			octets.Add(Encoding.UTF8.GetBytes(secret));
		}

		foreach (string secret in (string[])[AUTH, PRIV])
		{
			byte[] userKey = UsmKeyLocalizer.DeriveUserKey(SnmpAuthProtocol.Sha256, Encoding.UTF8.GetBytes(secret));
			octets.Add(userKey);
			octets.Add(UsmKeyLocalizer.Localize(SnmpAuthProtocol.Sha256, userKey, _engine.EngineId.Span));
		}

		return [COMMUNITY, AUTH, PRIV, .. octets.Select(Convert.ToBase64String), .. octets.Select(Convert.ToHexString)];
	}

	private void AssertClean(Exception? failure = null)
	{
		string[] texts = [.. Recorded(), failure?.ToString() ?? string.Empty];
		Assert.NotEmpty(_sinks.AuditEvents);

		// Hexadecimal is written in either case.
		Assert.All(Forms(), form => Assert.DoesNotContain(texts, text => text.Contains(form, StringComparison.OrdinalIgnoreCase)));
	}

	[Theory]
	[InlineData("V1")]
	[InlineData("V2c")]
	public async Task ACommunityRead_LeavesNoSecret(string version)
	{
		SnmpVersion asked = Enum.Parse<SnmpVersion>(version);

		string text = await RunAsync(Credentials(), credentials => OpenCommunity(asked, credentials, _patient), TestContext.Current.CancellationToken);

		Assert.Equal("agent", text);
		AssertClean();
	}

	[Fact]
	public async Task AnAuthenticatedAndPrivateRead_LeavesNoSecret()
	{
		string text = await RunAsync(Credentials(), credentials => OpenUser(credentials, _patient), TestContext.Current.CancellationToken);

		Assert.Equal("agent", text);
		AssertClean();
	}

	[Fact]
	public async Task ACommunityTheAgentDoesNotKnow_TimesOut_AndLeavesNoSecret()
	{
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync(
			Credentials(community: "another-community"), credentials => OpenCommunity(SnmpVersion.V2c, credentials, _impatient), TestContext.Current.CancellationToken));

		Assert.Contains(nameof(DeviceReadTimeoutException), failure.ToString(), StringComparison.Ordinal);
		AssertClean(failure);
	}

	// A wrong privacy secret makes the agent read noise, which it does not answer.
	[Theory]
	[InlineData("authentication", nameof(DeviceAuthenticationException))]
	[InlineData("privacy", nameof(DeviceReadTimeoutException))]
	[InlineData("silence", nameof(DeviceReadTimeoutException))]
	[InlineData("report", nameof(DeviceAuthenticationException))]
	public async Task AFailedUserRead_LeavesNoSecret(string fault, string expected)
	{
		switch (fault)
		{
			case "authentication":
				_engine.AddUser("tester", AgentAuthProtocol.Sha256, "another-secret", AgentPrivProtocol.Aes128, PRIV);
				break;
			case "privacy":
				_engine.AddUser("tester", AgentAuthProtocol.Sha256, AUTH, AgentPrivProtocol.Aes128, "another-secret");
				break;
			case "silence":
				_userAgent.Faults.DropNext(16);
				break;
			default:
				_engine.RejectNext(AgentReport.UnknownUserName);
				break;
		}

		TimeSpan attempt = fault is "privacy" or "silence" ? _impatient : _patient;

		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync(
			Credentials(), credentials => OpenUser(credentials, attempt), TestContext.Current.CancellationToken));

		Assert.Contains(expected, failure.ToString(), StringComparison.Ordinal);
		AssertClean(failure);
	}

	[Fact]
	public async Task AMissingSecret_FailsBeforeADatagram_AndLeavesNoSecret()
	{
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync(
			Credentials(priv: null), credentials => OpenUser(credentials, _patient), TestContext.Current.CancellationToken));

		Assert.Contains("usm.priv-secret", failure.ToString(), StringComparison.Ordinal);
		Assert.Equal(0, _userAgent.RequestsSeen);
		AssertClean(failure);
	}

	// A text that quotes the secrets by accident. The descriptor of the package declares no redaction of payloads, so the runner keeps only the length of one; a protocol that declares it has the credentials of
	// the call masked.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ASecretThatReachesATranscript_IsWithheldOrMasked(bool redacts)
	{
		string echo = $"echo {COMMUNITY} {AUTH} {PRIV} end";
		DeviceEndpointDescriptor registered = _services.GetRequiredService<IDeviceEndpointRegistry>().Descriptors.Single();
		Assert.False(registered.PayloadRedaction);
		DeviceEndpointRequest request = new()
		{
			Target = new DeviceTarget(HOST, 161, Credentials: Credentials(), DeviceKey: HOST),
			Descriptor = redacts ? Redacting(registered) : registered,
			Connect = (context, _) => ValueTask.FromResult(new DeviceEndpointConnection(OpenUser(context.Credentials, _patient), new DeviceEndpointInfo())),
		};

		_ = await _services.GetRequiredService<IDeviceOperationRunner>().RunAsync(
			request,
			new DeviceOperationSpec { Name = "snmp.get", Access = DeviceOperationAccess.Read, Summary = "snmp get" },
			(scope, _) =>
			{
				scope.Transcript.Record(TranscriptDirection.Read, new OperationPayload(PayloadFormat.Text, echo));
				return ValueTask.FromResult(string.Empty);
			},
			TestContext.Current.CancellationToken);

		// The entry must be there: a transcript that records nothing would hold no secret either.
		string recorded = Assert.Single(_sinks.TranscriptEntries, static entry => entry.Direction == TranscriptDirection.Read).Text!; // a read entry has a text
		if (redacts)
		{
			Assert.StartsWith("echo ", recorded, StringComparison.Ordinal);
			Assert.EndsWith(" end", recorded, StringComparison.Ordinal);
		}
		else
		{
			Assert.Equal(OperationPayload.Withheld(Encoding.UTF8.GetByteCount(echo)).Content, recorded);
		}

		AssertClean();
	}

	private static DeviceEndpointDescriptor Redacting(DeviceEndpointDescriptor descriptor) => new()
	{
		Key = descriptor.Key,
		TelemetryName = descriptor.TelemetryName,
		DefaultPort = descriptor.DefaultPort,
		Carrier = descriptor.Carrier,
		NetworkTransport = descriptor.NetworkTransport,
		AcceptedSecrets = descriptor.AcceptedSecrets,
		LeaseGroup = descriptor.LeaseGroup,
		DefaultCapacity = descriptor.DefaultCapacity,
		GuardEveryOperation = descriptor.GuardEveryOperation,
		PayloadRedaction = true,
	};

	// The fingerprint is what keeps one credential from another in the pool and in the lockout of a guard.
	[Fact]
	public async Task TheFingerprint_CoversEachSecretOfTheUser_AndNoKeyOfAnEngine()
	{
		async Task<string> FingerprintAsync(DeviceCredentials credentials, Func<DeviceCredentials, Connection> open)
		{
			int before = _sinks.GuardCalls.Count;
			_ = await RunAsync(credentials, open, TestContext.Current.CancellationToken);
			return _sinks.GuardCalls.Skip(before).Select(static attempt => attempt.CredentialFingerprint).Distinct(StringComparer.Ordinal).Single();
		}

		// The same credentials, first with an engine that has its keys derived from them, then without an engine at all.
		string used = await FingerprintAsync(Credentials(), credentials => OpenUser(credentials, _patient));
		Connection Nothing(DeviceCredentials _) => new(null, static _ => Task.FromResult(new SnmpPdu(SnmpPduType.Response, 0, 0, 0, [new SnmpVarBind(new SnmpOid(DESCRIPTION), new SnmpValue("agent"))])));
		string[] others =
		[
			await FingerprintAsync(Credentials(auth: "another-secret"), Nothing),
			await FingerprintAsync(Credentials(priv: "another-secret"), Nothing),
			await FingerprintAsync(Credentials(community: "another-community"), Nothing),
		];

		Assert.Equal(used, await FingerprintAsync(Credentials(), Nothing));
		Assert.Equal(4, others.Append(used).Distinct(StringComparer.Ordinal).Count());
	}

	private sealed class Connection(UdpSnmpExchange? exchange, Func<CancellationToken, Task<SnmpPdu>> get, IDisposable? session = null) : IAsyncDisposable
	{
		public Task<SnmpPdu> GetAsync(CancellationToken cancellationToken) => get(cancellationToken);

		public async ValueTask DisposeAsync()
		{
			session?.Dispose();
			if (exchange is not null)
			{
				await exchange.DisposeAsync();
			}
		}
	}

	private sealed class Loggers(ILoggerProvider provider) : ILoggerFactory
	{
		public ILogger CreateLogger(string categoryName) => provider.CreateLogger(categoryName);

		public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException("The factory has the one provider of the test.");

		public void Dispose()
		{
			// The provider belongs to the sinks.
		}
	}
}
