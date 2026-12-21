// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the discovery of the RESTCONF root resource from <c>/.well-known/host-meta</c> (RFC 8040 section 3.1 and RFC 6415) over the loopback server.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfRootDiscoveryTests
{
	private const string HOST = "device.invalid";

	private const string HOST_META = "/.well-known/host-meta";

	private const string PATH = "ex:interfaces";

	private const string NAMESPACE = "http://docs.oasis-open.org/ns/xri/xrd-1.0";

	private static RestConfContractHarness Harness(string? rootPath = null)
	{
		RestConfContractHarness harness = new(options => options.RootPath = rootPath);
		harness.Server.Data.DefineList("interface", "name");
		harness.Server.Data.Seed("""{"ex:interfaces":{"interface":[{"name":"eth0"}]}}""");
		return harness;
	}

	private static string Xrd(string links) => $"<XRD xmlns=\"{NAMESPACE}\">{links}</XRD>";

	private static string Link(string href) => $"<Link rel=\"restconf\" href=\"{href}\"/>";

	private static Task<RestConfResponse> GetAsync(RestConfContractHarness harness) =>
		harness.Client.GetAsync(harness.Target(HOST), new() { Path = PATH }, TestContext.Current.CancellationToken);

	private static IEnumerable<string> Paths(RestConfContractHarness harness) => harness.Server.Received.Select(static received => received.Address.AbsolutePath);

	/// <summary>
	/// Verifies that the root is asked for as an XRD document and that the request of the call goes below it.
	/// </summary>
	[Fact]
	public async Task TheRoot_IsDiscoveredAndUsed()
	{
		await using RestConfContractHarness harness = Harness();

		RestConfResponse response = await GetAsync(harness);

		Assert.True(response.Found);
		Assert.Equal([HOST_META, $"/restconf/data/{PATH}"], Paths(harness));
		RestConfReceived first = harness.Server.Received[0];
		Assert.Equal(("GET", $"https://{HOST}{HOST_META}", "application/xrd+xml"), (first.Method, first.Address.AbsoluteUri, first.Accept));
	}

	/// <summary>
	/// Verifies that the root of the link is taken, without its trailing slash, and that other links and templates are passed over.
	/// </summary>
	[Fact]
	public async Task TheLinkOfTheRoot_IsTakenAmongOthers()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.HostMetaBody(Xrd(
			"<Link rel=\"lrdd\" href=\"https://other.invalid/x\"/><Link rel=\"restconf\" template=\"/t/{uri}\"/><Property type=\"x\">y</Property>" + Link("/top/restconf/"))));

		RestConfResponse response = await GetAsync(harness);

		Assert.False(response.Found);
		Assert.Equal([HOST_META, $"/top/restconf/data/{PATH}"], Paths(harness));
	}

	/// <summary>
	/// Verifies that the root is discovered once for a connection, however many requests it carries.
	/// </summary>
	[Fact]
	public async Task TheRoot_IsDiscoveredOncePerConnection()
	{
		await using RestConfContractHarness harness = Harness();
		await using DeviceEndpointLease lease = await harness.Runner.OpenEndpointAsync(harness.NewRequest(HOST), TestContext.Current.CancellationToken);

		_ = await harness.Runner.RunAsync(lease, harness.ReadSpec, harness.ReadWork, TestContext.Current.CancellationToken);
		_ = await harness.Runner.RunAsync(lease, harness.ReadSpec, harness.ReadWork, TestContext.Current.CancellationToken);

		Assert.Equal(2, Paths(harness).Count(static path => path == $"/restconf/data/ietf-interfaces:interfaces"));
		_ = Assert.Single(Paths(harness), static path => path == HOST_META);
	}

	/// <summary>
	/// Verifies that a configured root is used as it is, without a discovery.
	/// </summary>
	[Fact]
	public async Task AConfiguredRoot_SkipsTheDiscovery()
	{
		await using RestConfContractHarness harness = Harness("/restconf");

		_ = await GetAsync(harness);

		Assert.Equal([$"/restconf/data/{PATH}"], Paths(harness));
	}

	private static async Task AssertRefusedAsync(RestConfContractHarness harness)
	{
		DeviceProtocolException failure = await Assert.ThrowsAsync<DeviceProtocolException>(() => GetAsync(harness));

		Assert.Contains("RestConfOptions.RootPath", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
		Assert.Equal([HOST_META], Paths(harness));
	}

	/// <summary>
	/// Verifies that a document without exactly one <c>restconf</c> link is refused.
	/// </summary>
	/// <param name="links">The links.</param>
	[Theory]
	[InlineData("")]
	[InlineData("<Link rel=\"restconf\" href=\"/a\"/><Link rel=\"restconf\" href=\"/b\"/>")]
	[InlineData("<Link rel=\"restconf\" template=\"/canary/{uri}\"/>")]
	[InlineData("<Link rel=\"restconf\"/>")]
	[InlineData("<Other><Link rel=\"restconf\" href=\"/canary\"/></Other>")]
	public async Task NotExactlyOneLink_IsRefused(string links)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.HostMetaBody(Xrd(links)));

		await AssertRefusedAsync(harness);
	}

	/// <summary>
	/// Verifies that a link that is not a path on the authority of the device is refused, so that no request or credential goes elsewhere.
	/// </summary>
	/// <param name="href">The link.</param>
	[Theory]
	[InlineData("https://canary.invalid/restconf")]
	[InlineData("//canary.invalid/restconf")]
	[InlineData("http://device.invalid/restconf")]
	[InlineData("https://device.invalid/canary")]
	[InlineData("https://canary@device.invalid/restconf")]
	[InlineData("canary")]
	[InlineData("/canary?x=1")]
	[InlineData("/canary#x")]
	[InlineData("/a/../canary")]
	[InlineData("/canary%2F..")]
	[InlineData("/canary\\x")]
	[InlineData("/canary x")]
	[InlineData("")]
	public async Task AForeignLink_IsRefused(string href)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.HostMetaBody(Xrd(Link(href))));

		await AssertRefusedAsync(harness);
	}

	/// <summary>
	/// Verifies that a document that is not a well-formed XRD document is refused, a document type included.
	/// </summary>
	/// <param name="document">The document.</param>
	[Theory]
	[InlineData("canary")]
	[InlineData("<XRD xmlns=\"http://docs.oasis-open.org/ns/xri/xrd-1.0\"><Link rel=\"restconf\" href=\"/a\"/>")]
	[InlineData("<XRD><Link rel=\"restconf\" href=\"/canary\"/></XRD>")]
	[InlineData("<canary xmlns=\"http://docs.oasis-open.org/ns/xri/xrd-1.0\"><Link rel=\"restconf\" href=\"/a\"/></canary>")]
	[InlineData("<!DOCTYPE XRD [<!ENTITY e \"canary\">]><XRD xmlns=\"http://docs.oasis-open.org/ns/xri/xrd-1.0\"><Link rel=\"restconf\" href=\"/&e;\"/></XRD>")]
	public async Task ADocumentThatIsNoXrd_IsRefused(string document)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.HostMetaBody(document));

		await AssertRefusedAsync(harness);
	}

	/// <summary>
	/// Verifies that a status other than 200 fails with a message that names the option, and that a redirect is not followed.
	/// </summary>
	/// <param name="status">The status.</param>
	[Theory]
	[InlineData(404)]
	[InlineData(410)]
	public async Task AnotherStatus_IsRefused(int status)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.Status(status));

		await AssertRefusedAsync(harness);
	}

	/// <summary>
	/// Verifies that the message tells of a redirect that is not followed for a 3xx answer only, and names the option for every status that a root path can help with.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="redirect">Whether it is a redirect.</param>
	[Theory]
	[InlineData(301, true)]
	[InlineData(307, true)]
	[InlineData(400, false)]
	[InlineData(404, false)]
	[InlineData(500, false)]
	public async Task OnlyARedirect_IsReportedAsOne(int status, bool redirect)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.Status(status));

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => GetAsync(harness));

		Assert.Contains($"status {status}", failure.Message, StringComparison.Ordinal);
		Assert.EndsWith(" Set RestConfOptions.RootPath.", failure.Message, StringComparison.Ordinal);
		Assert.Equal(redirect, failure.Message.Contains("a redirect is not followed", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a redirect of host-meta is not followed, although RFC 6415 asks a client to.
	/// </summary>
	[Fact]
	public async Task ARedirect_IsNotFollowed()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.Redirect("https://canary.invalid/.well-known/host-meta"));

		await AssertRefusedAsync(harness);
	}
}
