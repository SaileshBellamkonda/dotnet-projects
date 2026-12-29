// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the parsing of <c>rpc-error</c> (RFC 6241 section 4.3).</summary>
public sealed class NetConfRpcErrorParseTests
{
	private static NetConfReply Parse(string content) => NetConfReply.Parse(Encoding.UTF8.GetBytes(NetConfScriptedPeer.Reply("1", content)), 1 << 20);

	private static string Error(string tag, string severity = "error", string more = "") => $"<rpc-error><error-type>protocol</error-type><error-tag>{tag}</error-tag><error-severity>{severity}</error-severity>{more}</rpc-error>";

	/// <summary>Every field is kept, and the session id of a lock owner as a number.</summary>
	[Fact]
	public void AllFields_AreRead()
	{
		NetConfReply reply = Parse(Error("lock-denied", more: "<error-app-tag>app</error-app-tag><error-path>/a/b</error-path><error-message>why</error-message><error-info><session-id>454</session-id></error-info>"));

		NetConfRpcError error = Assert.Single(reply.Errors);
		Assert.Equal(("protocol", "lock-denied", NetConfErrorSeverity.Error, "app", "/a/b", "why"), (error.Type, error.Tag, error.Severity, error.AppTag, error.Path, error.Message));
		Assert.Equal(454u, error.LockOwner);
		Assert.Null(reply.Data);
		Assert.False(reply.Ok);
	}

	/// <summary>A warning is one; a severity that is missing or unknown counts as an error. Errors come first.</summary>
	[Fact]
	public void Severity_IsReadStrictly()
	{
		NetConfReply reply = Parse(Error("a", "warning") + Error("b", "info") + "<rpc-error/>");

		Assert.Equal([NetConfErrorSeverity.Error, NetConfErrorSeverity.Error, NetConfErrorSeverity.Warning], reply.Errors.Select(static error => error.Severity));
	}

	/// <summary>A peer cannot make the errors grow without bound, and warnings do not push an error out.</summary>
	[Fact]
	public void Errors_AreBounded()
	{
		NetConfReply reply = Parse(string.Concat(Enumerable.Repeat(Error("w", "warning"), 100)) + Error("in-use", more: $"<error-message>{new string('m', 100_000)}</error-message>"));

		Assert.Equal(64, reply.Errors.Count);
		NetConfRpcError error = Assert.Single(reply.Errors, static error => error.Severity == NetConfErrorSeverity.Error);
		Assert.Equal(1024, error.Message!.Length);
	}

	/// <summary>The data element keeps the namespace declarations of the reply, which values in it may use.</summary>
	[Fact]
	public void Data_KeepsTheDeclarationsOfTheReply()
	{
		NetConfReply reply = NetConfReply.Parse(Encoding.UTF8.GetBytes("<rpc-reply message-id=\"1\" xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\" xmlns:if=\"urn:if\"><data><t>if:ethernet</t></data></rpc-reply>"), 1 << 20);

		Assert.Contains("xmlns:if=\"urn:if\"", reply.Data, StringComparison.Ordinal);
		Assert.Contains("<t>if:ethernet</t>", reply.Data, StringComparison.Ordinal);
	}
}
