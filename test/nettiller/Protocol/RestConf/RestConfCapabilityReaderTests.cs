// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the reading of the YANG library (RFC 8525, and RFC 7895 for the older state) and of the capabilities of the server (RFC 8040 section 9) over the loopback server.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfCapabilityReaderTests
{
	private const string HOST = "device.invalid";

	private const string URN = "urn:ietf:params:restconf:capability:";

	private const string NMDA = "ietf-datastores:operational";

	private const string LIBRARY = """
		{"ietf-yang-library:yang-library":{
			"module-set":[{"name":"all",
				"module":[
					{"name":"ex","revision":"2024-01-01","namespace":"urn:ex","feature":["f"]},
					{"name":"plain","namespace":"urn:plain"}],
				"import-only-module":[{"name":"types","revision":"2020-01-01","namespace":"urn:types"}]}],
			"datastore":[{"name":"ietf-datastores:running","schema":"all"},{"name":"ietf-datastores:operational","schema":"all"}]}}
		""";

	private const string STATE = """{"ietf-yang-library:modules-state":{"module-set-id":"1","module":[{"name":"old","revision":"","namespace":"urn:old","conformance-type":"implement"},{"name":"types","revision":"2010-01-01","namespace":"urn:types","conformance-type":"import"}]}}""";

	private const string MONITORING = $$$$"""{"ietf-restconf-monitoring:restconf-state":{"capabilities":{"capability":["{{{{URN}}}}depth:1.0","{{{{URN}}}}yang-patch:1.0","{{{{URN}}}}defaults:1.0?basic-mode=explicit"]}}}""";

	// What Clixon answers when it does not serve ietf-restconf-monitoring. It writes its one error without the array that RFC 7951 asks for.
	private const string UNKNOWN_MODULE = """{"ietf-restconf:errors":{"error":{"error-type":"application","error-tag":"unknown-element","error-info":{"bad-element":"ietf-restconf-monitoring"},"error-severity":"error","error-message":"No such yang module prefix"}}}""";

	private static bool IsMonitoring(HttpRequestMessage request) => request.RequestUri!.AbsolutePath.Contains("ietf-restconf-monitoring:", StringComparison.Ordinal);

	private static RestConfContractHarness Harness(params string[] seeds)
	{
		RestConfContractHarness harness = new();
		foreach (string seed in seeds)
		{
			harness.Server.Data.Seed(seed);
		}

		return harness;
	}

	private static Task<RestConfCapabilities> ReadAsync(RestConfContractHarness harness) =>
		harness.Client.GetCapabilitiesAsync(harness.Target(HOST), TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that the modules, the datastores, the capability URIs and the version of the library are read, and that modules that are only imported are left out.
	/// </summary>
	[Fact]
	public async Task TheLibraryAndTheCapabilities_AreRead()
	{
		await using RestConfContractHarness harness = Harness(LIBRARY, MONITORING);

		RestConfCapabilities capabilities = await ReadAsync(harness);

		Assert.Equal("2019-01-04", capabilities.YangLibraryVersion);
		Assert.Equal(
			[new RestConfModule { Name = "ex", Revision = "2024-01-01", Namespace = "urn:ex" }, new RestConfModule { Name = "plain", Namespace = "urn:plain" }],
			capabilities.Modules);
		Assert.Equal(["ietf-datastores:running", NMDA], capabilities.Datastores);
		Assert.True(capabilities.SupportsDepth);
		Assert.True(capabilities.SupportsYangPatch);
		Assert.False(capabilities.SupportsFields);
		Assert.True(capabilities.SupportsNmda);
		Assert.True(capabilities.Has($"{URN}depth:1.0"));
		Assert.True(capabilities.Has($"{URN}defaults:1.0"));
		Assert.False(capabilities.Truncated);
	}

	/// <summary>
	/// Verifies that an older library is read from its module state, by its version or because the newer one is not there.
	/// </summary>
	/// <param name="version">The version that the device reports.</param>
	/// <param name="reads">How many library resources are asked for.</param>
	[Theory]
	[InlineData("2016-06-21", 1)]
	[InlineData("2019-01-04", 2)]
	public async Task AnOlderLibrary_IsReadFromItsModuleState(string version, int reads)
	{
		await using RestConfContractHarness harness = Harness(STATE);
		harness.Server.LibraryVersion = version;
		harness.Server.Faults.Add(RestConfFault.Status(404), static request => request.RequestUri!.AbsolutePath.EndsWith(":yang-library", StringComparison.Ordinal));

		RestConfCapabilities capabilities = await ReadAsync(harness);

		Assert.Equal([new RestConfModule { Name = "old", Namespace = "urn:old" }], capabilities.Modules);
		Assert.False(capabilities.SupportsNmda);
		Assert.Equal(reads, harness.Server.Received.Count(static request => request.Address.AbsolutePath.Contains("ietf-yang-library:", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that a device without a library and without capabilities yields an empty set and no failure.
	/// </summary>
	[Fact]
	public async Task ADeviceThatOffersNothing_YieldsAnEmptySet()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.Status(404), static request => request.RequestUri!.AbsolutePath.EndsWith(":yang-library", StringComparison.Ordinal));

		RestConfCapabilities capabilities = await ReadAsync(harness);

		Assert.Empty(capabilities.Modules);
		Assert.Empty(capabilities.Capabilities);
		Assert.False(capabilities.Truncated);
		_ = Assert.Single(harness.Sinks.LogEntries, static entry => entry.EventId == 7200);
	}

	/// <summary>
	/// Verifies that a server that says that it does not know the monitoring resource announces no capability, and that the answer is taken as whole.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="body">The body.</param>
	[Theory]
	[InlineData(400, UNKNOWN_MODULE)]
	[InlineData(400, """{"ietf-restconf:errors":{"error":[{"error-type":"protocol","error-tag":"unknown-element"}]}}""")]
	[InlineData(400, """{"ietf-restconf:errors":{"error":[{"error-type":"protocol","error-tag":"unknown-namespace"}]}}""")]
	[InlineData(404, "")]
	public async Task AServerThatDoesNotKnowTheMonitoringResource_AnnouncesNoCapability(int status, string body)
	{
		await using RestConfContractHarness harness = Harness(LIBRARY, MONITORING);
		harness.Server.Faults.Add(RestConfFault.ErrorBody(status, body), IsMonitoring);

		RestConfCapabilities capabilities = await ReadAsync(harness);

		Assert.NotEmpty(capabilities.Modules);
		Assert.Empty(capabilities.Capabilities);
		Assert.False(capabilities.Truncated);
	}

	/// <summary>
	/// Verifies that every other failure of the monitoring resource fails the read: another tag, a body that is no errors document and another status.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="body">The body.</param>
	[Theory]
	[InlineData(400, """{"ietf-restconf:errors":{"error":[{"error-tag":"invalid-value"}]}}""")]
	[InlineData(400, """{"ietf-restconf:errors":{"error":[{"error-tag":"unknown-element"},{"error-tag":"invalid-value"}]}}""")]
	[InlineData(400, """{"ietf-restconf:errors":{}}""")]
	[InlineData(400, "unknown-element")]
	[InlineData(400, "")]
	[InlineData(401, UNKNOWN_MODULE)]
	[InlineData(409, UNKNOWN_MODULE)]
	[InlineData(500, UNKNOWN_MODULE)]
	public async Task AnotherFailureOfTheMonitoringResource_FailsTheRead(int status, string body)
	{
		await using RestConfContractHarness harness = Harness(LIBRARY, MONITORING);
		harness.Server.Faults.Add(RestConfFault.ErrorBody(status, body), IsMonitoring);

		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => ReadAsync(harness));
	}

	/// <summary>
	/// Verifies that only the monitoring resource may be unknown: the same answer to the read of the library fails.
	/// </summary>
	[Fact]
	public async Task AnUnknownLibrary_WithStatus400_FailsTheRead()
	{
		await using RestConfContractHarness harness = Harness(LIBRARY, MONITORING);
		harness.Server.Faults.Add(RestConfFault.ErrorBody(400, UNKNOWN_MODULE), static request => request.RequestUri!.AbsolutePath.EndsWith(":yang-library", StringComparison.Ordinal));

		_ = await Assert.ThrowsAsync<DeviceProtocolException>(() => ReadAsync(harness));
	}

	/// <summary>
	/// Verifies that a refusal that says nothing about the library fails the read, so that a busy or forbidding server is not taken for a device without one.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="failure">The type of the failure.</param>
	[Theory]
	[InlineData(401, typeof(DeviceAuthenticationException))]
	[InlineData(403, typeof(DeviceAuthorizationException))]
	[InlineData(429, typeof(DeviceBusyException))]
	[InlineData(503, typeof(DeviceBusyException))]
	public async Task AFailureOfTheServer_FailsTheRead(int status, Type failure)
	{
		await using RestConfContractHarness harness = Harness(LIBRARY);
		harness.Server.Faults.Add(RestConfFault.Status(status), static request => request.RequestUri!.AbsolutePath.EndsWith(":yang-library", StringComparison.Ordinal));

		Assert.IsType(failure, await Assert.ThrowsAnyAsync<NetTillerException>(() => ReadAsync(harness)));
	}

	/// <summary>
	/// Verifies that reading the capabilities is one governed read, which the policy can deny before anything is sent.
	/// </summary>
	[Fact]
	public async Task TheRead_IsGoverned()
	{
		await using RestConfContractHarness harness = Harness(LIBRARY);
		harness.Sinks.PolicyVerdict = RecordingVerdict.Deny;

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ReadAsync(harness));

		Assert.Empty(harness.Server.Received);
	}

	/// <summary>
	/// Verifies that the information of a lease holds the capability URIs and the modules as opaque strings.
	/// </summary>
	[Fact]
	public async Task TheInformationOfALease_HoldsTheSets()
	{
		await using RestConfContractHarness harness = Harness(LIBRARY, MONITORING);

		DeviceEndpointRequest request = ((RestConfClient)harness.Client).CreateEndpointRequest(harness.Target(HOST), describe: true);
		await using DeviceEndpointLease lease = await harness.Runner.OpenEndpointAsync(request, TestContext.Current.CancellationToken);

		Assert.Contains($"{URN}depth:1.0", lease.Info.Capabilities);
		Assert.Contains("urn:ex?module=ex&revision=2024-01-01", lease.Info.Capabilities);
		Assert.Contains("urn:plain?module=plain", lease.Info.Capabilities);
		Assert.Equal("2019-01-04", lease.Info.Attributes["yang-library-version"]);
		Assert.False(lease.Info.Truncated);
	}

	/// <summary>
	/// Verifies that a lease opens and holds the modules of a server that does not know the monitoring resource.
	/// </summary>
	[Fact]
	public async Task ALease_OpensWithoutTheMonitoringResource()
	{
		await using RestConfContractHarness harness = Harness(LIBRARY, MONITORING);
		harness.Server.Faults.Add(RestConfFault.ErrorBody(400, UNKNOWN_MODULE), IsMonitoring);

		DeviceEndpointRequest request = ((RestConfClient)harness.Client).CreateEndpointRequest(harness.Target(HOST), describe: true);
		await using DeviceEndpointLease lease = await harness.Runner.OpenEndpointAsync(request, TestContext.Current.CancellationToken);

		Assert.Contains("urn:ex?module=ex&revision=2024-01-01", lease.Info.Capabilities);
		Assert.DoesNotContain($"{URN}depth:1.0", lease.Info.Capabilities);
	}

	/// <summary>
	/// Verifies that a datastore is named only to a device that reports the datastores of RFC 8527, and that nothing else is sent to one that does not.
	/// </summary>
	/// <param name="method">The method.</param>
	[Theory]
	[InlineData("GET")]
	[InlineData("DELETE")]
	public async Task ADatastore_OnADeviceWithoutNmda_IsRefused(string method)
	{
		await using RestConfContractHarness harness = Harness(STATE);
		harness.Server.LibraryVersion = "2016-06-21";
		RestConfRequest request = new() { Path = "ex:interfaces", Datastore = NMDA };
		DeviceTarget target = harness.Target(HOST);

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => method == "GET"
			? harness.Client.GetAsync(target, request, TestContext.Current.CancellationToken)
			: harness.Client.DeleteAsync(target, request, TestContext.Current.CancellationToken));

		Assert.DoesNotContain(harness.Server.Received, static received => received.Address.AbsolutePath.Contains("/ds/", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a call that names no datastore does not read the library.
	/// </summary>
	[Fact]
	public async Task ACallWithoutADatastore_DoesNotReadTheLibrary()
	{
		await using RestConfContractHarness harness = Harness(LIBRARY);

		_ = await harness.Client.GetAsync(harness.Target(HOST), new() { Path = "ex:interfaces" }, TestContext.Current.CancellationToken);

		_ = Assert.Single(harness.Server.Received);
	}
}
