// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of <see cref="IRestConfClient.GetAsync"/> (RFC 8040 section 4.3) over the loopback server, through the runner that a host registers.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfClientReadTests
{
	private const string HOST = "device.invalid";

	private const string PATH = "ex:interfaces/interface=eth0";

	private static RestConfContractHarness Harness(Action<RestConfOptions>? options = null)
	{
		RestConfContractHarness harness = new(options);
		harness.Server.Data.DefineList("interface", "name");
		harness.Server.Data.Seed("""{"ex:interfaces":{"interface":[{"name":"eth0","mtu":1500}]}}""");
		return harness;
	}

	private static Task<RestConfResponse> GetAsync(RestConfContractHarness harness, RestConfRequest request, string host = HOST) =>
		harness.Client.GetAsync(harness.Target(host), request, TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that a resource is read in either encoding, with its entity tag and time, and that the preferred encoding is asked for first.
	/// </summary>
	/// <param name="encoding">The encoding of the request.</param>
	/// <param name="accept">The <c>Accept</c> header that is expected.</param>
	/// <param name="value">What the body holds.</param>
	[Theory]
	[InlineData(null, "application/yang-data+json, application/yang-data+xml;q=0.9", "\"mtu\":1500")]
	[InlineData(RestConfEncoding.Xml, "application/yang-data+xml, application/yang-data+json;q=0.9", "<mtu>1500</mtu>")]
	public async Task AResource_IsReadInTheEncodingThatWasAskedFor(RestConfEncoding? encoding, string accept, string value)
	{
		await using RestConfContractHarness harness = Harness();

		RestConfResponse response = await GetAsync(harness, new() { Path = PATH, Encoding = encoding });

		Assert.Equal((200, true, false), (response.StatusCode, response.Found, response.Truncated));
		Assert.Equal(encoding ?? RestConfEncoding.Json, response.Payload!.Encoding);
		Assert.Contains(value, response.Payload.Content, StringComparison.Ordinal);
		Assert.NotNull(response.ETag);
		Assert.NotNull(response.LastModified);
		Assert.Null(response.PlannedText);
		RestConfReceived received = Assert.Single(harness.Server.Received);
		Assert.Equal("GET", received.Method);
		Assert.Equal($"https://{HOST}/restconf/data/{PATH}", received.Address.AbsoluteUri);
		Assert.Equal(accept, received.Accept);
	}

	/// <summary>
	/// Verifies that the query parameters and the datastore of the request reach the wire.
	/// </summary>
	/// <param name="datastore">The datastore.</param>
	/// <param name="address">The path and query that are expected.</param>
	[Theory]
	[InlineData(null, "/restconf/data/ex:interfaces/interface=eth0?content=config&depth=2")]
	[InlineData("ietf-datastores:operational", "/restconf/ds/ietf-datastores:operational/ex:interfaces/interface=eth0?content=config&depth=2")]
	public async Task TheQueryAndTheDatastore_ReachTheWire(string? datastore, string address)
	{
		await using RestConfContractHarness harness = Harness();

		_ = await GetAsync(harness, new() { Path = PATH, Datastore = datastore, Query = new() { Content = RestConfContent.Config, Depth = 2 } });

		Assert.Equal(address, Assert.Single(harness.Server.Received).Address.PathAndQuery);
	}

	/// <summary>
	/// Verifies that a resource that is not there is an answer and not a failure.
	/// </summary>
	[Fact]
	public async Task AMissingResource_IsNotFound()
	{
		await using RestConfContractHarness harness = Harness();

		RestConfResponse response = await GetAsync(harness, new() { Path = "ex:interfaces/interface=eth9" });

		Assert.Equal((404, false), (response.StatusCode, response.Found));
		Assert.Null(response.Payload);
	}

	/// <summary>
	/// Verifies that an answer without content has no payload.
	/// </summary>
	[Fact]
	public async Task NoContent_IsFoundWithoutAPayload()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.WrongStatus(204));

		RestConfResponse response = await GetAsync(harness, new() { Path = PATH });

		Assert.Equal((204, true), (response.StatusCode, response.Found));
		Assert.Null(response.Payload);
	}

	/// <summary>
	/// Verifies that every other status fails the call, with a message that holds the status and nothing of the body.
	/// </summary>
	/// <param name="status">The status.</param>
	[Theory]
	[InlineData(201)]
	[InlineData(302)]
	[InlineData(401)]
	[InlineData(500)]
	public async Task AnotherStatus_FailsAsAProtocolError(int status)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.WrongStatus(status));

		DeviceProtocolException failure = await Assert.ThrowsAsync<DeviceProtocolException>(() => GetAsync(harness, new() { Path = PATH }));

		Assert.Equal($"The device answered the read with status {status}.", failure.Message);
	}

	/// <summary>
	/// Verifies that a body over the limit fails the read and is never returned in part.
	/// </summary>
	[Fact]
	public async Task AResourceOverTheLimit_FailsTheRead()
	{
		await using RestConfContractHarness harness = Harness(static options => options.MaxResponseBytes = 16);

		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => GetAsync(harness, new() { Path = PATH }));
	}

	/// <summary>
	/// Verifies that nothing is sent without the root path, or to a host that is not one.
	/// </summary>
	/// <param name="rootPath">The root path of the options.</param>
	/// <param name="host">The host.</param>
	/// <param name="failure">The type of the failure.</param>
	[Theory]
	[InlineData(null, HOST, typeof(DeviceProtocolException))]
	[InlineData("/restconf", "other.invalid/x?", typeof(DeviceConnectionException))]
	public async Task WithoutARootOrAHost_NothingIsSent(string? rootPath, string host, Type failure)
	{
		await using RestConfContractHarness harness = Harness(options => options.RootPath = rootPath);

		Exception refusal = await Assert.ThrowsAnyAsync<Exception>(() => GetAsync(harness, new() { Path = PATH }, host));

		Assert.IsType(failure, refusal);
		Assert.Empty(harness.Server.Received);
	}

	/// <summary>
	/// Verifies that a read that the policy denies sends nothing.
	/// </summary>
	[Fact]
	public async Task ADeniedRead_SendsNothing()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Sinks.PolicyVerdict = RecordingVerdict.Deny;

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => GetAsync(harness, new() { Path = PATH }));

		Assert.Equal(0L, harness.Server.BytesReceived);
		Assert.Equal(0, harness.Server.ConnectionsOpened);
	}

	/// <summary>
	/// Verifies that a dry run returns the plan and sends nothing.
	/// </summary>
	[Fact]
	public async Task ADryRun_PlansAndSendsNothing()
	{
		await using RestConfContractHarness harness = Harness();

		RestConfResponse response = await GetAsync(harness, new() { Path = PATH, DryRun = true });

		Assert.Equal((0, false), (response.StatusCode, response.Found));
		Assert.StartsWith($"GET /data/{PATH}", response.PlannedText, StringComparison.Ordinal);
		Assert.Empty(harness.Server.Received);
	}
}
