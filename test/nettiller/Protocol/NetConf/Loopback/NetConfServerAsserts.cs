// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>What the tests of the server ask of a reply.</summary>
internal static class NetConfServerAsserts
{
	private static XNamespace Base => NetConfServerTestClient.Base;

	public static void Ok(XElement reply) => Assert.Equal(Base + "ok", Assert.Single(reply.Elements()).Name);

	public static string[] Tags(XElement reply) => [.. reply.Elements(Base + "rpc-error").Select(static error => error.Element(Base + "error-tag")!.Value)];

	public static void Error(XElement reply, string tag) => Assert.Equal([tag], Tags(reply));

	/// <summary>The content of the data element, without its namespace declarations, as one line.</summary>
	public static string Data(XElement reply) => string.Concat(reply.Element(Base + "data")!.Elements().Select(static element => element.ToString(SaveOptions.DisableFormatting)));
}
