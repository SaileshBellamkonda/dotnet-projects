// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.NetTiller.Protocol.RestConf.Loopback;

/// <content>YANG Patch (RFC 8072) and operation resources (RFC 8040 section 4.4.2).</content>
public sealed partial class RestConfLoopbackServerTests
{
	private const string PATCH_JSON = "application/yang-patch+json";

	private static string YangPatch(string edits) => $$$"""{"ietf-yang-patch:yang-patch":{"patch-id":"p1","edit":[{{{edits}}}]}}""";

	/// <summary>
	/// Verifies that the edits apply in order and answer <c>ok</c>.
	/// </summary>
	[Fact]
	public async Task YangPatch_AppliesItsEditsInOrder()
	{
		const string Edits = """
			{"edit-id":"a","operation":"create","target":"/interface=eth1","value":{"ex:interface":[{"name":"eth1","mtu":1}]}},
			{"edit-id":"b","operation":"merge","target":"/interface=eth1","value":{"ex:interface":[{"name":"eth1","mtu":2}]}},
			{"edit-id":"c","operation":"delete","target":"/interface=eth0"}
			""";

		using HttpResponseMessage response = await SendAsync("PATCH", INTERFACES, YangPatch(Edits), PATCH_JSON);
		using HttpResponseMessage read = await SendAsync("GET", INTERFACES);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		AssertJson("""{"ietf-yang-patch:yang-patch-status":{"patch-id":"p1","ok":[null]}}""", await TextAsync(response));
		AssertJson("""{"ex:interfaces":{"interface":[{"name":"eth1","mtu":2}]}}""", await TextAsync(read));
	}

	/// <summary>
	/// Verifies that an edit that fails is named and that nothing of the patch is applied (RFC 8072 section 3).
	/// </summary>
	[Fact]
	public async Task YangPatch_WithAFailingEdit_ChangesNothing()
	{
		const string Edits = """
			{"edit-id":"a","operation":"delete","target":"/interface=eth0"},
			{"edit-id":"b","operation":"delete","target":"/interface=eth9"}
			""";

		using HttpResponseMessage response = await SendAsync("PATCH", INTERFACES, YangPatch(Edits), PATCH_JSON);
		using HttpResponseMessage read = await SendAsync("GET", ETH0);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		string text = await TextAsync(response);
		Assert.Contains("\"edit-id\":\"b\"", text, StringComparison.Ordinal);
		Assert.Contains("data-missing", text, StringComparison.Ordinal);
		Assert.Equal(HttpStatusCode.OK, read.StatusCode);
	}

	/// <summary>
	/// Verifies that a declared operation answers its output or 204, and that another one is not there.
	/// </summary>
	[Fact]
	public async Task Operations_AnswerWhatWasDeclared()
	{
		_server.Operations["ex:ping"] = """{"ex:output":{"ok":true}}""";
		_server.Operations["ex:reboot"] = null;

		using HttpResponseMessage output = await SendAsync("POST", "/restconf/operations/ex:ping");
		using HttpResponseMessage empty = await SendAsync("POST", "/restconf/operations/ex:reboot");
		using HttpResponseMessage unknown = await SendAsync("POST", "/restconf/operations/ex:none");

		AssertJson("""{"ex:output":{"ok":true}}""", await TextAsync(output));
		Assert.Equal(HttpStatusCode.NoContent, empty.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
	}
}
