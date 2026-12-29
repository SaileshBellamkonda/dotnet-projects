// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>The elements of the base namespace that the server reads and writes (RFC 6241 sections 3.1, 4.3 and appendix A).</summary>
internal static class NetConfServerElements
{
	public static XNamespace Base { get; } = "urn:ietf:params:xml:ns:netconf:base:1.0";

	public static XElement Ok() => new(Base + "ok");

	public static XElement Error(string tag, string type = "protocol", string severity = "error", params XElement[] info) =>
		new(Base + "rpc-error",
			new XElement(Base + "error-type", type),
			new XElement(Base + "error-tag", tag),
			new XElement(Base + "error-severity", severity),
			info.Length == 0 ? null : new XElement(Base + "error-info", info));

	public static XElement LockDenied(uint owner) => Error("lock-denied", info: new XElement(Base + "session-id", owner));

	/// <summary>The local name of the one child of a parameter, such as the datastore of <c>target</c> or <c>source</c>.</summary>
	public static string? Choice(XElement operation, string parameter) => operation.Element(Base + parameter)?.Elements().FirstOrDefault()?.Name.LocalName;

	public static string? Text(XElement operation, string parameter) => operation.Element(Base + parameter)?.Value.Trim();
}
