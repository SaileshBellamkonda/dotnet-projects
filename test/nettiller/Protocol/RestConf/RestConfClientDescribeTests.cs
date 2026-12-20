// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of what the opening of a lease does with a device that refuses or garbles the reads that describe it, and of the root path in the description.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfClientDescribeTests
{
	private const string HOST = "device.invalid";

	private const string NMDA = "ietf-datastores:operational";

	private const string VERSION = "/yang-library-version";

	private const string LIBRARY = ":yang-library";

	private const string MONITORING = "/capabilities";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static RestConfContractHarness Harness(Action<RestConfOptions>? options = null)
	{
		RestConfContractHarness harness = new(options);
		harness.Server.Data.Seed("""{"ex:interfaces":{}}""");
		return harness;
	}

	private static void Fail(RestConfContractHarness harness, RestConfFault fault, string resource) =>
		harness.Server.Faults.Add(fault, request => request.RequestUri!.AbsolutePath.EndsWith(resource, StringComparison.Ordinal));

	private static Task<DeviceEndpointLease> OpenAsync(RestConfContractHarness harness) => harness.Client.OpenAsync(harness.Target(HOST), Token);

	private static bool HasModules(DeviceEndpointLease lease) => lease.Info.Capabilities.Any(static capability => capability.Contains("?module=", StringComparison.Ordinal));

	/// <summary>
	/// Verifies that a lease opens on a device that refuses a read of the library, and describes it as far as it could be read.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	/// <param name="resource">The resource that is refused.</param>
	/// <param name="modules">Whether the modules are still read.</param>
	[Theory]
	[InlineData(403, VERSION, true)]
	[InlineData(403, LIBRARY, false)]
	[InlineData(500, LIBRARY, false)]
	[InlineData(503, MONITORING, true)]
	public async Task ARefusedRead_DoesNotStopTheOpening(int status, string resource, bool modules)
	{
		await using RestConfContractHarness harness = Harness();
		Fail(harness, RestConfFault.Status(status), resource);

		await using DeviceEndpointLease lease = await OpenAsync(harness);

		Assert.Equal(modules, HasModules(lease));
		Assert.Equal("/restconf", lease.Info.Attributes["restconf-root"]);
	}

	/// <summary>
	/// Verifies that a library that is longer than the answers that are accepted leaves the description empty.
	/// </summary>
	[Fact]
	public async Task ALibraryThatIsTooLong_DoesNotStopTheOpening()
	{
		await using RestConfContractHarness harness = Harness(static options => options.MaxResponseBytes = 4096);
		Fail(harness, RestConfFault.BodyOfLength(8192), LIBRARY);

		await using DeviceEndpointLease lease = await OpenAsync(harness);

		Assert.False(HasModules(lease));
	}

	/// <summary>
	/// Verifies that a lost connection and a refused authentication still fail the opening.
	/// </summary>
	/// <param name="resource">The resource at which it happens.</param>
	[Theory]
	[InlineData(VERSION)]
	[InlineData(LIBRARY)]
	[InlineData(MONITORING)]
	public async Task ALostConnectionOrARefusedAuthentication_FailsTheOpening(string resource)
	{
		await using RestConfContractHarness harness = Harness();
		Fail(harness, RestConfFault.ConnectionFailure, resource);
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => OpenAsync(harness));

		// Until a credential is sent, a refused authentication is a protocol failure that names the status.
		Fail(harness, RestConfFault.Status(401), resource);
		_ = await Assert.ThrowsAsync<DeviceProtocolException>(() => OpenAsync(harness));
	}

	/// <summary>
	/// Verifies that a library that was not read at the opening is not kept: a request with a datastore reads it again.
	/// </summary>
	[Fact]
	public async Task ALibraryThatWasNotRead_IsReadAgainForADatastore()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Data.Seed("""{"ietf-yang-library:yang-library":{"datastore":[{"name":"ietf-datastores:operational","schema":"all"}]}}""");
		Fail(harness, RestConfFault.Status(403), LIBRARY);
		await using DeviceEndpointLease lease = await OpenAsync(harness);

		int sent = harness.Server.Received.Count;

		_ = await harness.Client.GetAsync(lease, new() { Path = "ex:interfaces", Datastore = NMDA }, Token);

		// The library is read again, and then the request goes to the datastore.
		Assert.Contains(harness.Server.Received.Skip(sent), static request => request.Address.AbsolutePath.EndsWith(LIBRARY, StringComparison.Ordinal));
		Assert.StartsWith($"/restconf/ds/{NMDA}/", harness.Server.Received[^1].Address.AbsolutePath, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that each connection that accepts any certificate warns once, naming the device and no certificate, and that a connection that judges it does not warn.
	/// </summary>
	/// <param name="untrusted">Whether any certificate is accepted.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AnyCertificateBeingAccepted_IsLoggedForEachConnection(bool untrusted)
	{
		await using RestConfContractHarness harness = Harness(options => options.Tls.AllowUntrustedServerCertificate = untrusted);

		for (int connection = 0; connection < 2; connection++)
		{
			_ = await harness.Client.GetAsync(harness.Target(HOST), new() { Path = "ex:interfaces" }, Token);
		}

		RecordedLogEntry[] warnings = [.. harness.Sinks.LogEntries.Where(static entry => entry.EventId == 7202)];
		Assert.Equal(untrusted ? 2 : 0, warnings.Length);
		Assert.All(warnings, static warning =>
		{
			Assert.Equal(LogLevel.Warning, warning.Level);
			Assert.Contains(HOST, warning.Text, StringComparison.Ordinal);
		});
	}

	/// <summary>
	/// Verifies that the information of a lease holds the root path that the connection found (RFC 8040 section 3.1).
	/// </summary>
	[Fact]
	public async Task ADiscoveredRootPath_IsInTheDescription()
	{
		await using RestConfContractHarness harness = Harness(static options => options.RootPath = null);

		await using DeviceEndpointLease lease = await OpenAsync(harness);

		Assert.Equal("/restconf", lease.Info.Attributes["restconf-root"]);
	}
}
