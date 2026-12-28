// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using TestKitTime = GoldBull.NetTiller.Testing.ManualTimeProvider;

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps;

/// <summary>
/// The three read steps: the contract result, the failure codes of the NETCONF error table (the types that the client raises for each error, which
/// <c>NetTillerFailureMapper</c> turns into a code), the deadline and the output bound.
/// </summary>
public sealed class NetConfReadStepTests
{
	private const string DATA = """<data xmlns="urn:ietf:params:xml:ns:netconf:base:1.0"><a xmlns="urn:x">1</a></data>""";

	private static NetConfFakeClient Answering(string xml) => new() { Answer = (_, _) => Task.FromResult(new NetConfResult { Xml = xml }) };

	[Fact(Timeout = 30_000)]
	public async Task GetAsync_WithAFilter_SendsItAndReturnsTheData()
	{
		// Arrange
		NetConfFakeClient client = Answering(DATA);
		await using ServiceProvider provider = NetConfStepHost.Build(client);

		// Act
		NetConfGetStepResultV1 result = await NetConfStepHost.Steps(provider).GetAsync(new NetConfGetStepRequestV1("""<a xmlns="urn:x"/>"""), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DATA, result.Data);
		Assert.False(result.Truncated);
		Assert.Equal(["get"], client.Calls);
		Assert.Equal("""<a xmlns="urn:x"/>""", Assert.Single(client.Filters)!.Subtree);
		Assert.Equal(NetConfStepHost.HOST, Assert.Single(client.Targets).Host);
	}

	[Theory(Timeout = 30_000)]
	[InlineData(NetConfStepDatastore.Running, "get-config Running")]
	[InlineData(NetConfStepDatastore.Candidate, "get-config Candidate")]
	[InlineData(NetConfStepDatastore.Startup, "get-config Startup")]
	public async Task GetConfigAsync_ReadsTheNamedDatastore(NetConfStepDatastore source, string call)
	{
		// Arrange
		NetConfFakeClient client = Answering(DATA);
		await using ServiceProvider provider = NetConfStepHost.Build(client);

		// Act
		NetConfGetConfigStepResultV1 result = await NetConfStepHost.Steps(provider).GetConfigAsync(new NetConfGetConfigStepRequestV1(source), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DATA, result.Data);
		Assert.Equal([call], client.Calls);
		Assert.Null(Assert.Single(client.Filters));
	}

	[Fact(Timeout = 30_000)]
	public async Task GetCapabilitiesAsync_ReturnsTheCapabilitiesAndTheFlags()
	{
		// Arrange
		NetConfFakeClient client = new()
		{
			Capabilities = new NetConfCapabilities
			{
				Capabilities = ["urn:ietf:params:netconf:base:1.1"],
				Models = [new NetConfModule("ietf-x", "urn:x", "2020-01-01"), new NetConfModule("ietf-y", null!, null)],
				SupportsCandidate = true,
				SupportsWritableRunning = true,
				SupportsConfirmedCommit = true,
				SupportsValidate = true,
				SupportsRollbackOnError = true,
				SupportsStartup = true,
				SupportsXPath = true,
				Truncated = true,
			},
		};
		await using ServiceProvider provider = NetConfStepHost.Build(client);

		// Act
		NetConfGetCapabilitiesStepResultV1 result = await NetConfStepHost.Steps(provider).GetCapabilitiesAsync(new NetConfGetCapabilitiesStepRequestV1(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["urn:ietf:params:netconf:base:1.1"], result.Capabilities);
		Assert.Equal([new NetConfStepModuleV1("ietf-x", "urn:x", "2020-01-01"), new NetConfStepModuleV1("ietf-y")], result.Modules);
		Assert.True(result is { SupportsCandidate: true, SupportsWritableRunning: true, SupportsConfirmedCommit: true, SupportsValidate: true, SupportsRollbackOnError: true, SupportsStartup: true, SupportsXPath: true, Truncated: true });
	}

	[Fact(Timeout = 30_000)]
	public async Task GetCapabilitiesAsync_OverTheOutputBound_Fails()
	{
		// Arrange
		NetConfFakeClient client = new() { Capabilities = new NetConfCapabilities { Capabilities = [new string('x', 70_000)] } };
		await using ServiceProvider provider = NetConfStepHost.Build(client);

		// Act
		(_, string code) = await NetConfStepHost.FailureOfAsync(() => NetConfStepHost.Steps(provider).GetCapabilitiesAsync(new NetConfGetCapabilitiesStepRequestV1(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, code);
	}

	[Fact(Timeout = 30_000)]
	public async Task GetAsync_OverTheOutputBound_FailsAndReturnsNoCutDocument()
	{
		// Arrange
		await using ServiceProvider provider = NetConfStepHost.Build(Answering($"<data>{new string('x', 70_000)}</data>"));

		// Act
		(StepFailureException failure, string code) = await NetConfStepHost.FailureOfAsync(() => NetConfStepHost.Steps(provider).GetAsync(new NetConfGetStepRequestV1(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, code);
		Assert.DoesNotContain("Rollback", failure.Message, StringComparison.Ordinal);
	}

	// The types that the client raises for each error tag of RFC 6241 appendix A and for the failures of a session.
	public static TheoryData<string, string> Failures { get; } = new()
	{
		{ nameof(DeviceAuthorizationException), DeviceErrorCodes.AUTHORIZATION_DENIED },
		{ nameof(DeviceProtocolException), DeviceErrorCodes.PROTOCOL_ERROR },
		{ nameof(DeviceBusyException), DeviceErrorCodes.DEVICE_BUSY },
		{ nameof(DeviceConfigException), DeviceErrorCodes.CONFIG_REJECTED },
		{ nameof(DeviceUnsupportedException), DeviceErrorCodes.UNSUPPORTED },
		{ nameof(DeviceOutputLimitExceededException), DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED },
		{ nameof(DeviceCommitOutcomeUnknownException), DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN },
		{ nameof(DeviceAuthenticationException), DeviceErrorCodes.AUTH_FAILED },
		{ nameof(DeviceConnectionException), DeviceErrorCodes.CONNECT_FAILED },
		{ nameof(DeviceConnectTimeoutException), DeviceErrorCodes.TIMEOUT },
	};

	private static NetTillerException Raise(string type) => type switch
	{
		nameof(DeviceAuthorizationException) => new DeviceAuthorizationException("refused"),
		nameof(DeviceProtocolException) => new DeviceProtocolException("refused"),
		nameof(DeviceBusyException) => new DeviceBusyException("refused"),
		nameof(DeviceConfigException) => new DeviceConfigException("refused"),
		nameof(DeviceUnsupportedException) => new DeviceUnsupportedException("refused"),
		nameof(DeviceOutputLimitExceededException) => new DeviceOutputLimitExceededException("refused"),
		nameof(DeviceCommitOutcomeUnknownException) => new DeviceCommitOutcomeUnknownException("refused"),
		nameof(DeviceAuthenticationException) => new DeviceAuthenticationException("refused"),
		nameof(DeviceConnectionException) => new DeviceConnectionException("refused"),
		_ => new DeviceConnectTimeoutException("refused"),
	};

	[Theory(Timeout = 30_000)]
	[MemberData(nameof(Failures))]
	public async Task ReadSteps_MapEveryFailureToItsCode(string type, string expected)
	{
		// Arrange
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromException<NetConfResult>(Raise(type)) };
		await using ServiceProvider provider = NetConfStepHost.Build(client);
		INetConfSteps steps = NetConfStepHost.Steps(provider);

		// Act
		(StepFailureException get, string getCode) = await NetConfStepHost.FailureOfAsync(() => steps.GetAsync(new NetConfGetStepRequestV1(), TestContext.Current.CancellationToken));
		(_, string configCode) = await NetConfStepHost.FailureOfAsync(() => steps.GetConfigAsync(new NetConfGetConfigStepRequestV1(), TestContext.Current.CancellationToken));
		(_, string capabilitiesCode) = await NetConfStepHost.FailureOfAsync(() => steps.GetCapabilitiesAsync(new NetConfGetCapabilitiesStepRequestV1(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal([expected, expected, expected], [getCode, configCode, capabilitiesCode]);
		Assert.DoesNotContain("Rollback=Unknown", get.Message, StringComparison.Ordinal);
	}

	[Theory(Timeout = 30_000)]
	[InlineData("<a")]
	[InlineData("</w><w>")]
	[InlineData("<!DOCTYPE a><a xmlns=\"urn:x\"/>")]
	[InlineData("")]
	[InlineData("text only")]
	public async Task GetAsync_WithAFilterThatIsNotElements_IsRefusedBeforeTheDevice(string filter)
	{
		// Arrange
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfStepHost.Build(client);
		INetConfSteps steps = NetConfStepHost.Steps(provider);

		// Act
		(_, string code) = await NetConfStepHost.FailureOfAsync(() => steps.GetAsync(new NetConfGetStepRequestV1(filter), TestContext.Current.CancellationToken));
		(_, string configCode) = await NetConfStepHost.FailureOfAsync(() => steps.GetConfigAsync(new NetConfGetConfigStepRequestV1(FilterXml: filter), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal([DeviceErrorCodes.UNSUPPORTED, DeviceErrorCodes.UNSUPPORTED], [code, configCode]);
		Assert.Empty(client.Calls);
	}

	[Fact(Timeout = 30_000)]
	public async Task ReadSteps_WithAFilterOverTheLimitOrAnUnknownDatastore_AreRefused()
	{
		// Arrange
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfStepHost.Build(client);
		INetConfSteps steps = NetConfStepHost.Steps(provider);
		string long_ = $"<a xmlns=\"urn:x\">{new string('x', NetConfStepConstants.MAX_FILTER_LENGTH)}</a>";

		// Act
		(_, string length) = await NetConfStepHost.FailureOfAsync(() => steps.GetAsync(new NetConfGetStepRequestV1(long_), TestContext.Current.CancellationToken));
		(_, string datastore) = await NetConfStepHost.FailureOfAsync(() => steps.GetConfigAsync(new NetConfGetConfigStepRequestV1((NetConfStepDatastore)9), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal([DeviceErrorCodes.UNSUPPORTED, DeviceErrorCodes.UNSUPPORTED], [length, datastore]);
		Assert.Empty(client.Calls);
	}

	[Fact(Timeout = 30_000)]
	public async Task GetAsync_WhenTheClientRefusesAnArgument_IsUnsupported()
	{
		// Arrange
		await using ServiceProvider provider = NetConfStepHost.Build(new NetConfFakeClient { Answer = (_, _) => Task.FromException<NetConfResult>(new ArgumentException("x")) });

		// Act
		(_, string code) = await NetConfStepHost.FailureOfAsync(() => NetConfStepHost.Steps(provider).GetAsync(new NetConfGetStepRequestV1(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, code);
	}

	[Fact(Timeout = 30_000)]
	public async Task GetAsync_WithNoData_ReturnsNone()
	{
		// Arrange
		await using ServiceProvider provider = NetConfStepHost.Build(new NetConfFakeClient());

		// Act
		NetConfGetStepResultV1 result = await NetConfStepHost.Steps(provider).GetAsync(new NetConfGetStepRequestV1(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(result.Data);
	}

	[Fact(Timeout = 30_000)]
	public async Task GetAsync_PastTheStepTimeout_IsATimeout()
	{
		// Arrange
		TestKitTime time = new();
		NetConfFakeClient client = new()
		{
			Answer = async (_, token) =>
			{
				await Task.Delay(Timeout.Infinite, token);
				return new NetConfResult();
			},
		};
		await using ServiceProvider provider = NetConfStepHost.Build(client, time: time);

		// Act
		Task<NetConfGetStepResultV1> running = NetConfStepHost.Steps(provider).GetAsync(new NetConfGetStepRequestV1(), TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromHours(1));
		(_, string code) = await NetConfStepHost.FailureOfAsync(() => running.WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
	}
}
