// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using TestKitTime = GoldBull.NetTiller.Testing.ManualTimeProvider;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// The three read activities: the contract result, the failure codes of the NETCONF error table (the types that the client raises for each error, which
/// <c>NetTillerFailureMapper</c> turns into a code), the deadline and the output bound.
/// </summary>
public sealed class NetConfReadActivityTests
{
	private const string DATA = """<data xmlns="urn:ietf:params:xml:ns:netconf:base:1.0"><a xmlns="urn:x">1</a></data>""";

	private static NetConfFakeClient Answering(string xml) => new() { Answer = (_, _) => Task.FromResult(new NetConfResult { Xml = xml }) };

	[Fact(Timeout = 30_000)]
	public async Task GetAsync_WithAFilter_SendsItAndReturnsTheData()
	{
		// Arrange
		NetConfFakeClient client = Answering(DATA);
		await using ServiceProvider provider = NetConfActivityHost.Build(client);

		// Act
		NetConfGetActivityResultV1 result = await NetConfActivityHost.Activities(provider).GetAsync(new NetConfGetActivityRequestV1("""<a xmlns="urn:x"/>""")).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DATA, result.Data);
		Assert.False(result.Truncated);
		Assert.Equal(["get"], client.Calls);
		Assert.Equal("""<a xmlns="urn:x"/>""", Assert.Single(client.Filters)!.Subtree);
		Assert.Equal(NetConfActivityHost.HOST, Assert.Single(client.Targets).Host);
	}

	[Theory(Timeout = 30_000)]
	[InlineData(NetConfActivityDatastore.Running, "get-config Running")]
	[InlineData(NetConfActivityDatastore.Candidate, "get-config Candidate")]
	[InlineData(NetConfActivityDatastore.Startup, "get-config Startup")]
	public async Task GetConfigAsync_ReadsTheNamedDatastore(NetConfActivityDatastore source, string call)
	{
		// Arrange
		NetConfFakeClient client = Answering(DATA);
		await using ServiceProvider provider = NetConfActivityHost.Build(client);

		// Act
		NetConfGetConfigActivityResultV1 result = await NetConfActivityHost.Activities(provider).GetConfigAsync(new NetConfGetConfigActivityRequestV1(source)).WaitAsync(TestContext.Current.CancellationToken);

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
		await using ServiceProvider provider = NetConfActivityHost.Build(client);

		// Act
		NetConfGetCapabilitiesActivityResultV1 result = await NetConfActivityHost.Activities(provider).GetCapabilitiesAsync(new NetConfGetCapabilitiesActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["urn:ietf:params:netconf:base:1.1"], result.Capabilities);
		Assert.Equal([new NetConfActivityModuleV1("ietf-x", "urn:x", "2020-01-01"), new NetConfActivityModuleV1("ietf-y")], result.Modules);
		Assert.True(result is { SupportsCandidate: true, SupportsWritableRunning: true, SupportsConfirmedCommit: true, SupportsValidate: true, SupportsRollbackOnError: true, SupportsStartup: true, SupportsXPath: true, Truncated: true });
	}

	[Fact(Timeout = 30_000)]
	public async Task GetCapabilitiesAsync_OverTheOutputBound_Fails()
	{
		// Arrange
		NetConfFakeClient client = new() { Capabilities = new NetConfCapabilities { Capabilities = [new string('x', 70_000)] } };
		await using ServiceProvider provider = NetConfActivityHost.Build(client);

		// Act
		(_, string code) = await NetConfActivityHost.FailureOfAsync(() => NetConfActivityHost.Activities(provider).GetCapabilitiesAsync(new NetConfGetCapabilitiesActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, code);
	}

	[Fact(Timeout = 30_000)]
	public async Task GetAsync_OverTheOutputBound_FailsAndReturnsNoCutDocument()
	{
		// Arrange
		await using ServiceProvider provider = NetConfActivityHost.Build(Answering($"<data>{new string('x', 70_000)}</data>"));

		// Act
		(DurableTaskFailureException failure, string code) = await NetConfActivityHost.FailureOfAsync(() => NetConfActivityHost.Activities(provider).GetAsync(new NetConfGetActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, code);
		Assert.DoesNotContain("Rollback", failure.Message, StringComparison.Ordinal);
	}

	public static TheoryData<string> Failures { get; } = [.. NetConfParityCases.Codes.Keys];

	[Theory(Timeout = 30_000)]
	[MemberData(nameof(Failures))]
	public async Task ReadActivities_MapEveryFailureToItsCode(string type)
	{
		// Arrange
		string expected = NetConfParityCases.Codes[type];
		NetConfFakeClient client = new() { Answer = (_, _) => Task.FromException<NetConfResult>(NetConfParityCases.Raise(type)) };
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		INetConfActivities activities = NetConfActivityHost.Activities(provider);

		// Act
		(DurableTaskFailureException get, string getCode) = await NetConfActivityHost.FailureOfAsync(() => activities.GetAsync(new NetConfGetActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken));
		(_, string configCode) = await NetConfActivityHost.FailureOfAsync(() => activities.GetConfigAsync(new NetConfGetConfigActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken));
		(_, string capabilitiesCode) = await NetConfActivityHost.FailureOfAsync(() => activities.GetCapabilitiesAsync(new NetConfGetCapabilitiesActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken));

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
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		INetConfActivities activities = NetConfActivityHost.Activities(provider);

		// Act
		(_, string code) = await NetConfActivityHost.FailureOfAsync(() => activities.GetAsync(new NetConfGetActivityRequestV1(filter)).WaitAsync(TestContext.Current.CancellationToken));
		(_, string configCode) = await NetConfActivityHost.FailureOfAsync(() => activities.GetConfigAsync(new NetConfGetConfigActivityRequestV1(FilterXml: filter)).WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal([DeviceErrorCodes.UNSUPPORTED, DeviceErrorCodes.UNSUPPORTED], [code, configCode]);
		Assert.Empty(client.Calls);
	}

	[Fact(Timeout = 30_000)]
	public async Task ReadActivities_WithAFilterOverTheLimitOrAnUnknownDatastore_AreRefused()
	{
		// Arrange
		NetConfFakeClient client = new();
		await using ServiceProvider provider = NetConfActivityHost.Build(client);
		INetConfActivities activities = NetConfActivityHost.Activities(provider);
		string long_ = $"<a xmlns=\"urn:x\">{new string('x', NetConfActivityConstants.MAX_FILTER_LENGTH)}</a>";

		// Act
		(_, string length) = await NetConfActivityHost.FailureOfAsync(() => activities.GetAsync(new NetConfGetActivityRequestV1(long_)).WaitAsync(TestContext.Current.CancellationToken));
		(_, string datastore) = await NetConfActivityHost.FailureOfAsync(() => activities.GetConfigAsync(new NetConfGetConfigActivityRequestV1((NetConfActivityDatastore)9)).WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal([DeviceErrorCodes.UNSUPPORTED, DeviceErrorCodes.UNSUPPORTED], [length, datastore]);
		Assert.Empty(client.Calls);
	}

	[Fact(Timeout = 30_000)]
	public async Task GetAsync_WhenTheClientRefusesAnArgument_IsUnsupported()
	{
		// Arrange
		await using ServiceProvider provider = NetConfActivityHost.Build(new NetConfFakeClient { Answer = (_, _) => Task.FromException<NetConfResult>(new ArgumentException("x")) });

		// Act
		(_, string code) = await NetConfActivityHost.FailureOfAsync(() => NetConfActivityHost.Activities(provider).GetAsync(new NetConfGetActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, code);
	}

	[Fact(Timeout = 30_000)]
	public async Task GetAsync_WithNoData_ReturnsNone()
	{
		// Arrange
		await using ServiceProvider provider = NetConfActivityHost.Build(new NetConfFakeClient());

		// Act
		NetConfGetActivityResultV1 result = await NetConfActivityHost.Activities(provider).GetAsync(new NetConfGetActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(result.Data);
	}

	[Fact(Timeout = 30_000)]
	public async Task GetAsync_PastTheActivityTimeout_IsATimeout()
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
		await using ServiceProvider provider = NetConfActivityHost.Build(client, time: time);

		// Act
		Task<NetConfGetActivityResultV1> running = NetConfActivityHost.Activities(provider).GetAsync(new NetConfGetActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromHours(1));
		(_, string code) = await NetConfActivityHost.FailureOfAsync(() => running.WaitAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
	}
}
