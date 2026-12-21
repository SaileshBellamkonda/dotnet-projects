// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>What a device reported for a YANG Patch.</summary>
/// <param name="Ok">Whether the whole patch was applied.</param>
/// <param name="GlobalTags">The error tags of the patch as a whole.</param>
/// <param name="Edits">The status of the edits that the device reported.</param>
internal sealed record RestConfPatchStatus(bool Ok, IReadOnlyList<string> GlobalTags, IReadOnlyList<RestConfEditStatus> Edits);

/// <summary>
/// Writes the <c>yang-patch</c> body of RFC 8072 section 2.2 and reads its <c>yang-patch-status</c> (section 2.3).
/// </summary>
/// <remarks>
/// Of a status only the identifiers of the request and error tags of the form of RFC 8040 section 7 are kept, because everything else is text of the device.
/// </remarks>
internal static partial class RestConfYangPatch
{
	private const string NAMESPACE = "urn:ietf:params:xml:ns:yang:ietf-yang-patch";

	private const int MAX_EDITS = 64;

	private const int MAX_TEXT_LENGTH = 256;

	private const int MAX_TAGS = 8;

	private const string UNKNOWN_TAG = "unknown";

	/// <summary>Writes the body of a patch, after checking it.</summary>
	/// <param name="patchId">The <c>patch-id</c>.</param>
	/// <param name="comment">The <c>comment</c>, or <see langword="null"/>.</param>
	/// <param name="encoding">The encoding of the body and of every value.</param>
	/// <param name="path">The path of the resource that the patch targets, empty for the datastore.</param>
	/// <param name="edits">The edits, in the order they apply.</param>
	/// <param name="maxBytes">The most bytes the values and the built body may have.</param>
	/// <returns>The UTF-8 bytes to send.</returns>
	/// <exception cref="ArgumentException">The patch breaks a rule of RFC 8072 or of this package; the message never repeats a value.</exception>
	internal static ReadOnlyMemory<byte> Build(string patchId, string? comment, RestConfEncoding encoding, string path, IReadOnlyList<RestConfEdit> edits, int maxBytes = RestConfOptions.MAX_RESPONSE_BYTES_CEILING)
	{
		ArgumentNullException.ThrowIfNull(edits);
		RequireText(patchId);
		if (comment is not null)
		{
			RequireText(comment);
		}

		if (edits.Count is 0 or > MAX_EDITS)
		{
			throw Refused("A YANG Patch has from 1 to 64 edits.");
		}

		HashSet<string> ids = new(StringComparer.Ordinal);
		long size = 0;
		foreach (RestConfEdit edit in edits)
		{
			size += Require(edit, encoding, path);
			RequireSize(size, maxBytes);
			if (!ids.Add(edit.EditId))
			{
				throw Refused("The identifiers of the edits of a YANG Patch are unique.");
			}
		}

		ReadOnlyMemory<byte> body = encoding == RestConfEncoding.Xml ? Xml(patchId, comment, edits) : Json(patchId, comment, edits);
		RequireSize(body.Length, maxBytes);
		return body;
	}

	/// <summary>Reads the status of a patch.</summary>
	/// <param name="payload">A decoded body.</param>
	/// <param name="editIds">The identifiers that the request holds; others are dropped.</param>
	/// <returns>The status, or <see langword="null"/> when the body is not a status that says <c>ok</c> or names errors.</returns>
	internal static RestConfPatchStatus? ParseStatus(RestConfPayload payload, IReadOnlyCollection<string> editIds)
	{
		ArgumentNullException.ThrowIfNull(payload);
		ArgumentNullException.ThrowIfNull(editIds);
		if (payload.Encoding == RestConfEncoding.Xml)
		{
			XElement root = RestConfPayloadCodec.ParseXml(payload);
			XNamespace ns = NAMESPACE;
			return root.Name.LocalName == "yang-patch-status"
				? Status(
					root.Element(ns + "ok") is not null,
					Tags(root.Element(ns + "global-errors") ?? root.Element(ns + "errors")),
					[.. (root.Element(ns + "edit-status")?.Elements(ns + "edit") ?? []).Take(editIds.Count).Select(edit =>
						Edit(edit.Element(ns + "edit-id")?.Value, edit.Element(ns + "ok") is not null, Tags(edit.Element(ns + "errors"))))],
					editIds)
				: null;
		}

		using JsonDocument document = RestConfPayloadCodec.ParseJson(payload);

		// RFC 8072 appendix A.1.4 shows the root under the module of RESTCONF.
		if ((Member(document.RootElement, "ietf-yang-patch:yang-patch-status") ?? Member(document.RootElement, "ietf-restconf:yang-patch-status")) is not { } status)
		{
			return null;
		}

		JsonElement[] edits = Member(status, "edit-status") is { } editStatus ? Items(Member(editStatus, "edit"), editIds.Count) : [];
		return Status(
			Member(status, "ok") is not null,
			Tags(Member(status, "global-errors") ?? Member(status, "errors")),
			[.. edits.Select(static edit => Edit(Text(edit, "edit-id"), Member(edit, "ok") is not null, Tags(Member(edit, "errors"))))],
			editIds);
	}

	// An edit that the request does not hold counts for the outcome and is not kept.
	private static RestConfPatchStatus? Status(bool ok, string[] global, RestConfEditStatus[] edits, IReadOnlyCollection<string> editIds)
	{
		bool failed = global.Length > 0 || edits.Any(static edit => !edit.Succeeded);
		return ok || failed ? new(ok && !failed, global, [.. edits.Where(edit => editIds.Contains(edit.EditId))]) : null;
	}

	private static RestConfEditStatus Edit(string? id, bool ok, string[] tags) => new() { EditId = id ?? string.Empty, Succeeded = ok && tags.Length == 0, ErrorTags = tags };

	private static string[] Tags(XElement? errors) => errors is null
		? []
		: [.. errors.Elements().Where(static error => error.Name.LocalName == "error")
			.Take(MAX_TAGS)
			.Select(static error => Tag(error.Elements().FirstOrDefault(static child => child.Name.LocalName == "error-tag")?.Value))];

	private static string[] Tags(JsonElement? errors) => errors is { } container
		? [.. Items(Member(container, "error"), MAX_TAGS).Select(static error => Tag(Text(error, "error-tag")))]
		: [];

	private static string Tag(string? value) => value is not null && ErrorTag().IsMatch(value) ? value : UNKNOWN_TAG;

	private static JsonElement? Member(JsonElement parent, string name) =>
		parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out JsonElement member) ? member : null;

	// Only as many entries as can matter are taken from a list of the device.
	private static JsonElement[] Items(JsonElement? list, int max) => list is { ValueKind: JsonValueKind.Array } array ? [.. array.EnumerateArray().Take(max)] : [];

	private static string? Text(JsonElement parent, string name) => Member(parent, name) is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

	private static void RequireSize(long size, int maxBytes)
	{
		if (size > maxBytes)
		{
			throw Refused("The body of the YANG Patch is larger than the limit of a payload.");
		}
	}

	// RFC 8072 section 2.5: which operations take a value, a place and a point. Returns the bytes of the value.
	private static int Require(RestConfEdit edit, RestConfEncoding encoding, string path)
	{
		if (edit is null || string.IsNullOrWhiteSpace(edit.EditId) || !Enum.IsDefined(edit.Operation))
		{
			throw Refused("An edit has an identifier and an operation of RFC 8072.");
		}

		// The identifier is written into messages and plans, so it stays on one line.
		if (edit.EditId.Any(static character => char.IsControl(character) || character is '\u2028' or '\u2029'))
		{
			throw Refused("The identifier of an edit holds no control character or line break.");
		}

		RequireText(edit.EditId);
		RequireText(edit.Target);
		bool valued = edit.Operation is RestConfEditOperation.Create or RestConfEditOperation.Merge or RestConfEditOperation.Replace or RestConfEditOperation.Insert;
		if (valued != (edit.Value is not null))
		{
			throw Refused("A value goes with create, merge, replace and insert, and only with those.");
		}

		if (edit.Where is { } where && (!Enum.IsDefined(where) || edit.Operation is not (RestConfEditOperation.Insert or RestConfEditOperation.Move)))
		{
			throw Refused("Where goes with insert and move only.");
		}

		if ((edit.Where is RestConfInsertPosition.Before or RestConfInsertPosition.After) != (edit.Point is not null))
		{
			throw Refused("A point goes with a where of before or after, and only with those.");
		}

		if (edit.Point is { } point)
		{
			if (!point.StartsWith('/') || point.Length == 1)
			{
				throw Refused("A point starts with a slash and names an entry.");
			}

			// A point is read as a target is: below the resource of the request.
			RestConfResourcePath.Require(path.Length == 0 ? point[1..] : $"{path}/{point[1..]}", nameof(edit));
		}

		if (edit.Value is { } value)
		{
			if (value.Encoding != encoding)
			{
				throw Refused("The values of a YANG Patch have the encoding of the patch.");
			}

			return RestConfPayloadCodec.Encode(value, RestConfOptions.MAX_RESPONSE_BYTES_CEILING).Length;
		}

		return 0;
	}

	// A character that XML does not take, such as an unpaired surrogate or most control characters, is refused in both encodings.
	private static void RequireText(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		try
		{
			_ = text.Length <= MAX_TEXT_LENGTH * 8 ? XmlConvert.VerifyXmlChars(text) : throw Refused("A text of a YANG Patch is too long.");
		}
		catch (XmlException)
		{
			// The message of the parser quotes the character.
			throw Refused("A text of a YANG Patch holds a character that cannot be sent.");
		}
	}

	private static ArgumentException Refused(string message) => new(message);

#pragma warning disable CA1308 // the operation and the place are written as RFC 8072 spells them
	private static string Name<T>(T value)
		where T : struct, Enum => value.ToString().ToLowerInvariant();
#pragma warning restore CA1308

	private static ReadOnlyMemory<byte> Json(string patchId, string? comment, IReadOnlyList<RestConfEdit> edits)
	{
		ArrayBufferWriter<byte> buffer = new();
		using (Utf8JsonWriter writer = new(buffer))
		{
			writer.WriteStartObject();
			writer.WriteStartObject("ietf-yang-patch:yang-patch");
			writer.WriteString("patch-id", patchId);
			if (comment is not null)
			{
				writer.WriteString("comment", comment);
			}

			writer.WriteStartArray("edit");
			foreach (RestConfEdit edit in edits)
			{
				writer.WriteStartObject();
				writer.WriteString("edit-id", edit.EditId);
				writer.WriteString("operation", Name(edit.Operation));
				writer.WriteString("target", edit.Target);
				if (edit.Point is { } point)
				{
					writer.WriteString("point", point);
				}

				if (edit.Where is { } where)
				{
					writer.WriteString("where", Name(where));
				}

				if (edit.Value is { } value)
				{
					writer.WritePropertyName("value");
					using JsonDocument document = RestConfPayloadCodec.ParseJson(value);
					document.RootElement.WriteTo(writer);
				}

				writer.WriteEndObject();
			}

			writer.WriteEndArray();
			writer.WriteEndObject();
			writer.WriteEndObject();
		}

		return buffer.WrittenMemory;
	}

	private static ReadOnlyMemory<byte> Xml(string patchId, string? comment, IReadOnlyList<RestConfEdit> edits)
	{
		XNamespace ns = NAMESPACE;
		XElement patch = new(ns + "yang-patch", new XElement(ns + "patch-id", patchId), comment is null ? null : new XElement(ns + "comment", comment));
		foreach (RestConfEdit edit in edits)
		{
			patch.Add(new XElement(
				ns + "edit",
				new XElement(ns + "edit-id", edit.EditId),
				new XElement(ns + "operation", Name(edit.Operation)),
				new XElement(ns + "target", edit.Target),
				edit.Point is null ? null : new XElement(ns + "point", edit.Point),
				edit.Where is { } where ? new XElement(ns + "where", Name(where)) : null,
				edit.Value is { } value ? new XElement(ns + "value", RestConfPayloadCodec.ParseXml(value)) : null));
		}

		return Encoding.UTF8.GetBytes(patch.ToString(SaveOptions.DisableFormatting));
	}

	// The tags of RFC 8040 section 7 are lower-case words with hyphens.
	[GeneratedRegex(@"^[a-z][a-z\-]{0,31}\z", RegexOptions.CultureInvariant)]
	private static partial Regex ErrorTag();
}
