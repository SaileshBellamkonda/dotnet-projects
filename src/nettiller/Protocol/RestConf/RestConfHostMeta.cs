// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Reads the path of the RESTCONF root resource from a host-meta document (RFC 8040 section 3.1, RFC 6415 sections 2 and 3).
/// </summary>
/// <remarks>
/// The device controls the document, so the link is taken only as a path on the authority that was asked: a link that names a scheme or a host would send later requests, and their credential, elsewhere.
/// </remarks>
internal static class RestConfHostMeta
{
	private const string NAMESPACE = "http://docs.oasis-open.org/ns/xri/xrd-1.0";

	private const int MAX_DEPTH = 64;

	private const int MAX_ROOT_LENGTH = 1024;

	private const string SET_ROOT_PATH = " Set RestConfOptions.RootPath.";

	/// <summary>Reads the document.</summary>
	/// <param name="body">The bytes of the document, already bounded by the exchange.</param>
	/// <returns>The path of the root resource, without a trailing slash unless it is the whole path.</returns>
	/// <exception cref="DeviceProtocolException">The document is not an XRD document, does not hold exactly one <c>restconf</c> link or the link is not a path; the message holds nothing of the document.</exception>
	internal static string RootPath(ReadOnlyMemory<byte> body)
	{
		List<string?> links = [];
		try
		{
			using MemoryStream stream = new(body.ToArray(), writable: false);
			using XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = body.Length + 1L, MaxCharactersFromEntities = 1024 });
			if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "XRD" || reader.NamespaceURI != NAMESPACE)
			{
				throw NotXrd();
			}

			// The whole document is read, so that a broken one is refused.
			while (reader.Read())
			{
				if (reader.Depth >= MAX_DEPTH)
				{
					throw NotXrd();
				}

				// RFC 6415 section 4.1: a link with a template is about other resources.
				if (reader is { NodeType: XmlNodeType.Element, Depth: 1, LocalName: "Link", NamespaceURI: NAMESPACE }
					&& reader.GetAttribute("rel") == "restconf" && reader.GetAttribute("template") is null)
				{
					links.Add(reader.GetAttribute("href"));
				}
			}
		}
		catch (XmlException)
		{
			// The message of the parser quotes the document.
			throw NotXrd();
		}

		if (links.Count != 1)
		{
			throw new DeviceProtocolException("The host-meta document of the device does not hold exactly one restconf link." + SET_ROOT_PATH);
		}

		if (links[0] is not { Length: <= MAX_ROOT_LENGTH } href || !RestConfOptionsValidator.IsRootPath(href))
		{
			throw new DeviceProtocolException("The restconf link of the host-meta document of the device is not a path on the device." + SET_ROOT_PATH);
		}

		string trimmed = href.TrimEnd('/');
		return trimmed.Length == 0 ? "/" : trimmed;
	}

	private static DeviceProtocolException NotXrd() => new("The host-meta document of the device is not a well-formed XRD document." + SET_ROOT_PATH);
}
