// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The media types of RESTCONF (RFC 8040 sections 5.2 and 11.3, RFC 8072 section 2).
/// </summary>
internal static class RestConfMediaTypes
{
	private const string DATA_JSON = "application/yang-data+json";

	private const string DATA_XML = "application/yang-data+xml";

	/// <summary>Gets the type of YANG data in an encoding.</summary>
	/// <param name="encoding">The encoding.</param>
	/// <returns>The media type.</returns>
	internal static string For(RestConfEncoding encoding) => encoding == RestConfEncoding.Xml ? DATA_XML : DATA_JSON;

	/// <summary>Gets the type of a YANG Patch in an encoding.</summary>
	/// <param name="encoding">The encoding.</param>
	/// <returns>The media type.</returns>
	internal static string PatchFor(RestConfEncoding encoding) => encoding == RestConfEncoding.Xml ? "application/yang-patch+xml" : "application/yang-patch+json";

	/// <summary>Gets the value of <c>Accept</c>: both encodings, the preferred one first.</summary>
	/// <param name="preferred">The preferred encoding.</param>
	/// <returns>The header value.</returns>
	internal static string Accept(RestConfEncoding preferred) =>
		$"{For(preferred)}, {For(preferred == RestConfEncoding.Json ? RestConfEncoding.Xml : RestConfEncoding.Json)};q=0.9";

	/// <summary>Gets the encoding of a response from its <c>Content-Type</c>.</summary>
	/// <param name="contentType">The header value, or <see langword="null"/>; its parameters are ignored.</param>
	/// <returns>The encoding.</returns>
	/// <exception cref="DeviceProtocolException">The type is none of those that are asked for; the message does not repeat it.</exception>
	internal static RestConfEncoding EncodingOf(string? contentType)
	{
		ReadOnlySpan<char> type = contentType;
		int parameters = type.IndexOf(';');
		type = (parameters < 0 ? type : type[..parameters]).Trim();
		return type.Equals(DATA_JSON, StringComparison.OrdinalIgnoreCase) ? RestConfEncoding.Json
			: type.Equals(DATA_XML, StringComparison.OrdinalIgnoreCase) ? RestConfEncoding.Xml
			: throw new DeviceProtocolException("The response of the device has a content type that was not asked for.");
	}
}
