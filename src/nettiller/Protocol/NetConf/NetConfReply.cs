// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Globalization;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>One <c>rpc-reply</c> (RFC 6241 sections 4.2 to 4.4 and appendix A).</summary>
/// <param name="MessageId">The echoed <c>message-id</c>, or <see langword="null"/> when the reply has none.</param>
/// <param name="Ok">Whether the reply holds <c>ok</c>.</param>
/// <param name="Data">The <c>data</c> element with the namespace declarations of the reply, or <see langword="null"/>.</param>
/// <param name="Errors">The errors and warnings, at most 64, errors before warnings.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed record NetConfReply(string? MessageId, bool Ok, string? Data, IReadOnlyList<NetConfRpcError> Errors)
{
	private const int MAX_ERRORS = 64;

	private const int MAX_FIELD_LENGTH = 256;

	private const int MAX_TEXT_LENGTH = 1024;

	private static readonly XNamespace _base = NetConfNamespaces.BASE;

	/// <summary>Parses a message.</summary>
	/// <param name="message">The message.</param>
	/// <param name="maxBytes">The limit of the message.</param>
	/// <returns>The reply.</returns>
	/// <exception cref="DeviceProtocolException">The message is no <c>rpc-reply</c> or no acceptable XML.</exception>
	internal static NetConfReply Parse(byte[] message, int maxBytes)
	{
		XElement reply = NetConfXml.Read(message, maxBytes, static reader => XElement.Load(reader));
		if (reply.Name != _base + "rpc-reply")
		{
			throw new DeviceProtocolException("The NETCONF server sent a message that is no reply.");
		}

		return new((string?)reply.Attribute("message-id"), reply.Element(_base + "ok") is not null, DataOf(reply), ErrorsOf(reply));
	}

	// A value inside the data may use a prefix that the reply declares, so the declarations go with the element.
	private static string? DataOf(XElement reply)
	{
		if (reply.Element(_base + "data") is not { } element)
		{
			return null;
		}

		XElement data = new(element);
		foreach (XAttribute declaration in reply.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration && attribute.Name.LocalName != "xmlns"))
		{
			if (data.Attribute(declaration.Name) is null)
			{
				data.Add(new XAttribute(declaration));
			}
		}

		return data.ToString(SaveOptions.DisableFormatting);
	}

	// A peer must not make the list grow without bound, and its warnings must not push an error out.
	private static ReadOnlyCollection<NetConfRpcError> ErrorsOf(XElement reply)
	{
		List<NetConfRpcError> errors = [];
		List<NetConfRpcError> warnings = [];
		foreach (XElement element in reply.Elements(_base + "rpc-error"))
		{
			NetConfErrorSeverity severity = Text(element, "error-severity", MAX_FIELD_LENGTH) == "warning" ? NetConfErrorSeverity.Warning : NetConfErrorSeverity.Error;
			List<NetConfRpcError> list = severity == NetConfErrorSeverity.Warning ? warnings : errors;
			if (list.Count < MAX_ERRORS)
			{
				list.Add(new()
				{
					Type = Text(element, "error-type", MAX_FIELD_LENGTH),
					Tag = Text(element, "error-tag", MAX_FIELD_LENGTH),
					Severity = severity,
					AppTag = Text(element, "error-app-tag", MAX_FIELD_LENGTH),
					Path = Text(element, "error-path", MAX_TEXT_LENGTH),
					Message = Text(element, "error-message", MAX_TEXT_LENGTH),
					LockOwner = uint.TryParse(element.Element(_base + "error-info")?.Element(_base + "session-id")?.Value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out uint owner) ? owner : null,
				});
			}
		}

		return errors.Concat(warnings).Take(MAX_ERRORS).ToList().AsReadOnly();
	}

	private static string? Text(XElement error, string name, int length) =>
		error.Element(_base + name)?.Value.Trim() is { } text ? text.Length > length ? text[..length] : text : null;
}
