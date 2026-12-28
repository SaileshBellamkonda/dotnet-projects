// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

using static GoldBull.NetTiller.Protocol.NetConf.Loopback.NetConfServerAsserts;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>
/// Tests of the datastores and reads of the server: subtree filtering (RFC 6241 section 6), XPath (section 8.9), <c>get</c> and <c>get-config</c> (sections 7.1 and 7.7), <c>copy-config</c> and <c>delete-config</c>
/// (sections 7.3 and 7.4). The data follows the shape of the examples of section 6.4.
/// </summary>
public sealed class NetConfServerDatastoreTests
{
	private const string NS = "http://example.com/schema/1.2/config";

	private const string ROOT = "<user><name>root</name><type>superuser</type><full-name>Charlie Root</full-name><company-info><dept>1</dept><id>1</id></company-info></user>";

	private const string FRED = "<user><name>fred</name><type>admin</type><full-name>Fred Flintstone</full-name><company-info><dept>2</dept><id>2</id></company-info></user>";

	private const string BARNEY = "<user><name>barney</name><type>admin</type><full-name>Barney Rubble</full-name><company-info><dept>2</dept><id>3</id></company-info></user>";

	private const string GET = "<get-config><source><running/></source>";

	private static string Top(string users) => $"<top xmlns=\"{NS}\"><users>{users}</users></top>";

	private static NetConfLoopbackServer Server(params string[] capabilities)
	{
		NetConfLoopbackServer server = new(null, ["base:1.1", .. capabilities]);
		server.Datastores.Load("running", Top(ROOT + FRED + BARNEY));
		return server;
	}

	private static string Subtree(string filter) => $"{GET}<filter type=\"subtree\">{filter}</filter></get-config>";

	private static async Task<string> FilteredAsync(string filter)
	{
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(Server());
		return Data(await client.RpcAsync(Subtree(filter)));
	}

	/// <summary>Section 6.4.1 and 6.3: no filter returns everything, an empty filter nothing.</summary>
	[Fact]
	public async Task NoFilterAndAnEmptyFilter()
	{
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(Server());

		Assert.Equal(Top(ROOT + FRED + BARNEY), Data(await client.RpcAsync(GET + "</get-config>")));
		Assert.Empty(Data(await client.RpcAsync(Subtree(string.Empty))));
	}

	/// <summary>Sections 6.2.1 and 6.4.2: a namespace selects, an unqualified element matches every namespace.</summary>
	[Fact]
	public async Task NamespaceSelection()
	{
		Assert.Equal(Top(ROOT + FRED + BARNEY), await FilteredAsync($"<top xmlns=\"{NS}\"><users/></top>"));
		Assert.Equal(Top(ROOT + FRED + BARNEY), await FilteredAsync("<top xmlns=\"\"/>"));
		Assert.Empty(await FilteredAsync("<top xmlns=\"urn:other\"/>"));
	}

	/// <summary>Section 6.4.3: a selection node returns that leaf of every entry.</summary>
	[Fact]
	public async Task SelectionNodes() =>
		Assert.Equal(
			Top("<user><name>root</name></user><user><name>fred</name></user><user><name>barney</name></user>"),
			await FilteredAsync($"<top xmlns=\"{NS}\"><users><user><name/></user></users></top>"));

	/// <summary>Section 6.4.4: a content match node alone returns the whole entry that matches, with surrounding white space ignored.</summary>
	[Fact]
	public async Task ContentMatchAlone() =>
		Assert.Equal(Top(FRED), await FilteredAsync($"<top xmlns=\"{NS}\"><users><user><name> fred </name></user></users></top>"));

	/// <summary>Sections 6.2.5 and 6.4.5: with selection nodes beside it, the match and the selected leaves; two matches are both needed.</summary>
	[Fact]
	public async Task ContentMatchWithSelections()
	{
		Assert.Equal(
			Top("<user><name>fred</name><type>admin</type><full-name>Fred Flintstone</full-name></user>"),
			await FilteredAsync($"<top xmlns=\"{NS}\"><users><user><name>fred</name><type/><full-name/></user></users></top>"));
		Assert.Equal(Top(BARNEY), await FilteredAsync($"<top xmlns=\"{NS}\"><users><user><type>admin</type><full-name>Barney Rubble</full-name></user></users></top>"));
		Assert.Empty(await FilteredAsync($"<top xmlns=\"{NS}\"><users><user><name>fred</name><type>superuser</type></user></users></top>"));
	}

	/// <summary>Section 6.4.6: several subtrees of one list are combined.</summary>
	[Fact]
	public async Task SeveralSubtrees_AreCombined() =>
		Assert.Equal(
			Top("<user><name>root</name><company-info><dept>1</dept><id>1</id></company-info></user><user><name>fred</name><company-info><id>2</id></company-info></user>"),
			await FilteredAsync($"<top xmlns=\"{NS}\"><users><user><name>root</name><company-info/></user><user><name>fred</name><company-info><id/></company-info></user></users></top>"));

	/// <summary>Section 6.2.2 and 6.4.7: an attribute in the filter has to be on the node.</summary>
	[Fact]
	public async Task AttributeMatch()
	{
		NetConfLoopbackServer server = Server();
		server.Datastores.Load("running", $"<top xmlns=\"{NS}\"><interfaces><interface ifName=\"eth0\"><mtu>1500</mtu></interface><interface ifName=\"lo\"><mtu>65536</mtu></interface></interfaces></top>");
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		string data = Data(await client.RpcAsync(Subtree($"<top xmlns=\"{NS}\"><interfaces><interface ifName=\"eth0\"/></interfaces></top>")));

		Assert.Equal($"<top xmlns=\"{NS}\"><interfaces><interface ifName=\"eth0\"><mtu>1500</mtu></interface></interfaces></top>", data);
	}

	/// <summary>A filter the server does not model fails loudly and returns no data: mixed content (section 6.2.5) and an unknown filter type.</summary>
	/// <param name="filter">The filter element.</param>
	[Theory]
	[InlineData("<filter type=\"subtree\"><top>text<users/></top></filter>")]
	[InlineData("<filter type=\"regex\"/>")]
	public async Task AnUnmodelledFilter_IsRefused(string filter)
	{
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(Server());

		Error(await client.RpcAsync(GET + filter + "</get-config>"), "operation-not-supported");
	}

	/// <summary>Section 8.9: an XPath filter with the prefixes of its element, only with <c>:xpath</c>; a result that is no node set is an invalid value.</summary>
	[Fact]
	public async Task XPathFilter()
	{
		string query = $"{GET}<filter type=\"xpath\" xmlns:t=\"{NS}\" select=\"/t:top/t:users/t:user[t:name='fred']/t:type\"/></get-config>";
		await using NetConfServerTestClient with = await NetConfServerTestClient.OpenAsync(Server("xpath:1.0"));
		await using NetConfServerTestClient without = await NetConfServerTestClient.OpenAsync(Server());

		Assert.Equal(Top("<user><type>admin</type></user>"), Data(await with.RpcAsync(query)));
		Error(await with.RpcAsync($"{GET}<filter type=\"xpath\" select=\"count(/*)\"/></get-config>"), "invalid-value");
		Error(await without.RpcAsync(query), "operation-not-supported");
	}

	/// <summary>Sections 7.1 and 7.7: <c>get</c> has the state data too, <c>get-config</c> the configuration only.</summary>
	[Fact]
	public async Task Get_ReturnsTheStateData()
	{
		NetConfLoopbackServer server = Server();
		server.Datastores.Load("state", "<counters xmlns=\"urn:example:state\"><in>5</in></counters>");
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		Assert.EndsWith("<in>5</in></counters>", Data(await client.RpcAsync("<get/>")), StringComparison.Ordinal);
		Assert.DoesNotContain("counters", Data(await client.RpcAsync(GET + "</get-config>")), StringComparison.Ordinal);
	}

	/// <summary>Sections 8.3 and 8.7: a datastore exists only with its capability.</summary>
	/// <param name="datastore">The datastore.</param>
	/// <param name="capability">Its capability.</param>
	[Theory]
	[InlineData("candidate", "candidate:1.0")]
	[InlineData("startup", "startup:1.0")]
	public async Task ADatastore_NeedsItsCapability(string datastore, string capability)
	{
		string query = $"<get-config><source><{datastore}/></source></get-config>";
		await using NetConfServerTestClient with = await NetConfServerTestClient.OpenAsync(Server(capability));
		await using NetConfServerTestClient without = await NetConfServerTestClient.OpenAsync(Server());

		Assert.NotNull((await with.RpcAsync(query)).Element(NetConfServerTestClient.Base + "data"));
		Error(await without.RpcAsync(query), "invalid-value");
	}

	/// <summary>Section 7.3: copy between datastores and from an inline configuration; the same source and target is an invalid value.</summary>
	[Fact]
	public async Task CopyConfig()
	{
		NetConfLoopbackServer server = Server("startup:1.0", "writable-running:1.0");
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		Ok(await client.RpcAsync("<copy-config><target><startup/></target><source><running/></source></copy-config>"));
		Assert.Equal(server.Datastores.Read("running"), server.Datastores.Read("startup"));

		Ok(await client.RpcAsync("<copy-config><target><running/></target><source><config><x xmlns=\"urn:example\"/></config></source></copy-config>"));
		Assert.Equal("<x xmlns=\"urn:example\" />", server.Datastores.Read("running"));

		Error(await client.RpcAsync("<copy-config><target><running/></target><source><running/></source></copy-config>"), "invalid-value");
		Error(await client.RpcAsync("<copy-config><target><candidate/></target><source><running/></source></copy-config>"), "invalid-value");
	}

	/// <summary>Sections 7.4 and 7.5: startup can be deleted, candidate and running cannot, and a lock of another session refuses.</summary>
	[Fact]
	public async Task DeleteConfig()
	{
		NetConfLoopbackServer server = Server("startup:1.0", "candidate:1.0");
		server.Datastores.Load("startup", Top(ROOT));
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		Ok(await client.RpcAsync("<delete-config><target><startup/></target></delete-config>"));
		Assert.Empty(server.Datastores.Read("startup"));
		Error(await client.RpcAsync("<delete-config><target><candidate/></target></delete-config>"), "invalid-value");
		Error(await client.RpcAsync("<delete-config><target><running/></target></delete-config>"), "invalid-value");

		server.Locks.HoldForOther("startup");
		Error(await client.RpcAsync("<delete-config><target><startup/></target></delete-config>"), "in-use");
		Error(await client.RpcAsync("<copy-config><target><startup/></target><source><running/></source></copy-config>"), "in-use");
	}
}
