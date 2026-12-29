// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

using static GoldBull.NetTiller.Protocol.NetConf.Loopback.NetConfServerAsserts;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>
/// Tests of <c>edit-config</c> (RFC 6241 section 7.2), <c>validate</c> (section 8.6), <c>commit</c> and <c>discard-changes</c> (section 8.3).
/// </summary>
[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "The arguments are the inline data of the theories.")]
public sealed class NetConfServerEditTests
{
	private const string NS = "urn:example";

	private const string A = "<user><name>a</name><role>x</role></user>";

	private const string B = "<user><name>b</name><role>y</role></user>";

	private static string Users(string users) => users.Length == 0 ? $"<users xmlns=\"{NS}\" />" : $"<users xmlns=\"{NS}\">{users}</users>";

	private static string Edit(string users, string target = "candidate", string options = "") =>
		$"<edit-config><target><{target}/></target>{options}<config><users xmlns=\"{NS}\">{users}</users></config></edit-config>";

	private static NetConfLoopbackServer Server(params string[] capabilities)
	{
		NetConfLoopbackServer server = new(null, capabilities.Length == 0 ? ["base:1.1", "candidate:1.0", "validate:1.1", "rollback-on-error:1.0", "writable-running:1.0"] : ["base:1.1", .. capabilities]);
		server.Datastores.Load("running", Users(A));
		server.Datastores.Load("candidate", Users(A));
		return server;
	}

	/// <summary>Each value of the <c>operation</c> attribute and of <c>default-operation</c>: what the candidate holds afterwards.</summary>
	/// <param name="edit">The entries of the edit.</param>
	/// <param name="options">The parameters before the configuration.</param>
	/// <param name="expected">The entries afterwards.</param>
	[Theory]
	[InlineData(B, "", A + B)]
	[InlineData("<user><name>a</name><role>z</role></user>", "", "<user><name>a</name><role>z</role></user>")]
	[InlineData("<user><name>a</name><note>n</note></user>", "", "<user><name>a</name><role>x</role><note>n</note></user>")]
	[InlineData("<user nc:operation=\"replace\"><name>a</name></user>", "", "<user><name>a</name></user>")]
	[InlineData("<user nc:operation=\"create\"><name>b</name><role>y</role></user>", "", A + B)]
	[InlineData("<user nc:operation=\"delete\"><name>a</name></user>", "", "")]
	[InlineData("<user nc:operation=\"remove\"><name>a</name></user>", "", "")]
	[InlineData("<user nc:operation=\"remove\"><name>nobody</name></user>", "", A)]
	[InlineData("<user><name>a</name><role nc:operation=\"delete\"/></user>", "<default-operation>none</default-operation>", "<user><name>a</name></user>")]
	[InlineData(B, "<default-operation>replace</default-operation>", B)]
	[InlineData(B, "<default-operation>none</default-operation>", A)]
	public async Task EditConfig_AppliesTheOperation(string edit, string options, string expected)
	{
		NetConfLoopbackServer server = Server();
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		XElement reply = await client.RpcAsync(Edit(edit, options: options));

		if (edit == B && options.Contains("none", StringComparison.Ordinal))
		{
			Error(reply, "data-missing");
		}
		else
		{
			Ok(reply);
		}

		Assert.Equal(XElement.Parse(Users(expected)).ToString(SaveOptions.DisableFormatting), server.Datastores.Read("candidate"));
		Assert.Equal(XElement.Parse(Users(A)).ToString(SaveOptions.DisableFormatting), server.Datastores.Read("running"));
	}

	/// <summary>Every error tag the server raises itself, each by its clause.</summary>
	/// <param name="operation">The operation.</param>
	/// <param name="tag">The tag.</param>
	[Theory]
	[InlineData("<edit-config><target><candidate/></target><config><users xmlns=\"urn:example\"><user nc:operation=\"create\"><name>a</name></user></users></config></edit-config>", "data-exists")]
	[InlineData("<edit-config><target><candidate/></target><config><users xmlns=\"urn:example\"><user nc:operation=\"delete\"><name>q</name></user></users></config></edit-config>", "data-missing")]
	[InlineData("<edit-config><target><candidate/></target><config><users xmlns=\"urn:example\"><user nc:operation=\"explode\"><name>q</name></user></users></config></edit-config>", "bad-attribute")]
	[InlineData("<edit-config><target><startup/></target><config/></edit-config>", "invalid-value")]
	[InlineData("<edit-config><target><candidate/></target></edit-config>", "missing-element")]
	[InlineData("<edit-config><target><candidate/></target><default-operation>create</default-operation><config/></edit-config>", "invalid-value")]
	[InlineData("<validate><source><config><invalid/></config></source></validate>", "operation-failed")]
	[InlineData("<kill-session><session-id>0</session-id></kill-session>", "invalid-value")]
	[InlineData("<frobnicate/>", "operation-not-supported")]
	public async Task AnError_CarriesTheTagOfItsClause(string operation, string tag)
	{
		NetConfLoopbackServer server = Server();
		server.RejectsConfig = static config => config.Descendants().Any(static element => element.Name.LocalName == "invalid");
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		Error(await client.RpcAsync(operation), tag);
	}

	/// <summary>Sections 7.2 and 8: an edit or an option without its capability is not supported.</summary>
	/// <param name="operation">The operation.</param>
	[Theory]
	[InlineData("<edit-config><target><running/></target><config/></edit-config>")]
	[InlineData("<edit-config><target><candidate/></target><config/></edit-config>")]
	[InlineData("<commit/>")]
	[InlineData("<discard-changes/>")]
	[InlineData("<validate><source><running/></source></validate>")]
	public async Task WithoutTheCapability_IsNotSupported(string operation)
	{
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(Server("xpath:1.0"));

		Error(await client.RpcAsync(operation), "operation-not-supported");
	}

	/// <summary>Section 7.2, <c>error-option</c>: stop keeps what was applied before the error, continue also what follows, rollback nothing.</summary>
	/// <param name="errorOption">The option.</param>
	/// <param name="expected">The entries afterwards.</param>
	/// <param name="errors">The number of errors.</param>
	[Theory]
	[InlineData("stop-on-error", A + B, 1)]
	[InlineData("continue-on-error", A + B + "<user><name>c</name></user>", 2)]
	[InlineData("rollback-on-error", A, 1)]
	public async Task ErrorOption(string errorOption, string expected, int errors)
	{
		NetConfLoopbackServer server = Server();
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		XElement reply = await client.RpcAsync(Edit(
			B + "<user nc:operation=\"create\"><name>a</name></user><user><name>c</name></user><user nc:operation=\"delete\"><name>q</name></user>",
			options: $"<error-option>{errorOption}</error-option>"));

		Assert.Equal(errors, Tags(reply).Length);
		Assert.Equal(XElement.Parse(Users(expected)).ToString(SaveOptions.DisableFormatting), server.Datastores.Read("candidate"));
	}

	/// <summary>Sections 7.2 and 8.6, <c>test-option</c>: test-then-set refuses a configuration that fails, set applies it, test-only changes nothing.</summary>
	/// <param name="testOption">The option, or empty for the default.</param>
	/// <param name="name">The name of the new entry.</param>
	/// <param name="applied">Whether the candidate changes.</param>
	[Theory]
	[InlineData("", "bad", false)]
	[InlineData("<test-option>test-then-set</test-option>", "bad", false)]
	[InlineData("<test-option>set</test-option>", "bad", true)]
	[InlineData("<test-option>test-only</test-option>", "good", false)]
	public async Task TestOption(string testOption, string name, bool applied)
	{
		NetConfLoopbackServer server = Server();
		server.RejectsConfig = static config => config.Descendants().Any(static element => element.Value == "bad");
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);
		string before = server.Datastores.Read("candidate");

		XElement reply = await client.RpcAsync(Edit($"<user><name>{name}</name></user>", options: testOption));

		Assert.Equal(applied, before != server.Datastores.Read("candidate"));
		Assert.Equal(name == "bad" && !applied ? ["operation-failed"] : Array.Empty<string>(), Tags(reply));
	}

	/// <summary>Sections 8.3.4 and 8.6.4: the candidate is one for all sessions; commit makes it running, discard resets it, validate judges it.</summary>
	[Fact]
	public async Task TheSharedCandidate()
	{
		NetConfLoopbackServer server = Server();
		server.RejectsConfig = static config => config.Descendants().Any(static element => element.Value == "bad");
		await using NetConfServerTestClient writer = await NetConfServerTestClient.OpenAsync(server);
		await using NetConfServerTestClient other = await NetConfServerTestClient.OpenAsync(server);
		const string CANDIDATE = "<get-config><source><candidate/></source></get-config>";

		Ok(await writer.RpcAsync(Edit(B)));
		Assert.Equal(Users(A + B), Data(await other.RpcAsync(CANDIDATE)));
		Ok(await other.RpcAsync("<discard-changes/>"));
		Assert.Equal(Users(A), Data(await writer.RpcAsync(CANDIDATE)));

		Ok(await writer.RpcAsync(Edit(B)));
		Ok(await writer.RpcAsync("<validate><source><candidate/></source></validate>"));
		Ok(await other.RpcAsync("<commit/>"));
		Assert.Equal(server.Datastores.Read("candidate"), server.Datastores.Read("running"));
		Assert.Contains("<name>b</name>", server.Datastores.Read("running"), StringComparison.Ordinal);

		Ok(await writer.RpcAsync(Edit("<user><name>bad</name></user>", options: "<test-option>set</test-option>")));
		Error(await writer.RpcAsync("<validate><source><candidate/></source></validate>"), "operation-failed");
	}

	/// <summary>Section 7.2: running is edited directly with <c>:writable-running</c>.</summary>
	[Fact]
	public async Task EditOfRunning()
	{
		NetConfLoopbackServer server = Server();
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		Ok(await client.RpcAsync(Edit(B, "running")));

		Assert.Contains("<name>b</name>", server.Datastores.Read("running"), StringComparison.Ordinal);
	}
}
