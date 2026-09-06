// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Unicode;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Reads an inventory from JSON: an array of objects whose members are the fields of a <see cref="DeviceInventoryEntry"/>.
/// </summary>
/// <remarks>
/// <para>
/// The reader uses <see cref="JsonDocument"/> only, so it needs no serializer and no reflection. The format is strict on purpose, because a file that is read at the root of a fleet is data from outside: comments and trailing
/// commas are refused, a member that is repeated is refused (also when it is repeated in another letter case, as <c>host</c> and <c>HOST</c> are the same member), nesting is limited to the array, an entry and its attributes, a
/// member that is not part of the format is refused (so a password put in a file by mistake is an error, not a value that is quietly ignored), and a value of the wrong type is refused. Member names are matched ignoring case, and a
/// <see langword="null"/> optional member is the same as a missing one.
/// </para>
/// <para>
/// Every refusal is an <see cref="InvalidDataException"/> with a fixed text; no <see cref="JsonException"/> and no <see cref="InvalidOperationException"/> is kept, because their text can quote the file. A string or a
/// member name with an escaped surrogate that has no partner (<c>\ud800</c> alone) is valid to the reader of <see cref="JsonDocument"/> and fails only later, when the names are compared for a repeat or a string is read as
/// text, so it is refused as invalid JSON at that point.
/// </para>
/// </remarks>
internal static class DeviceInventoryJson
{
	// Depth 1 is the array, 2 an entry, 3 its attributes: a value nested any deeper is not part of the format.
	private static readonly JsonDocumentOptions _options = new()
	{
		MaxDepth = 3,
		AllowTrailingCommas = false,
		CommentHandling = JsonCommentHandling.Disallow,
		AllowDuplicateProperties = false,
	};

	/// <summary>Reads the entries of a JSON inventory.</summary>
	/// <param name="content">The bytes of the file.</param>
	/// <param name="limits">The bounds of the file.</param>
	/// <param name="cancellationToken">A token to observe between entries.</param>
	/// <returns>The entries, in file order; empty for a file with nothing in it.</returns>
	/// <exception cref="InvalidDataException">The file is not valid; the message is fixed text.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	internal static List<DeviceInventoryEntry> Parse(ReadOnlyMemory<byte> content, InventoryLimits limits, CancellationToken cancellationToken)
	{
		ReadOnlyMemory<byte> text = InventoryText.WithoutByteOrderMark(content);
		if (InventoryText.IsBlank(text.Span))
		{
			return [];
		}

		if (!Utf8.IsValid(text.Span))
		{
			throw new InvalidDataException(FileDeviceInventorySource.NOT_VALID_JSON_MESSAGE);
		}

		using JsonDocument document = Open(text);
		JsonElement root = document.RootElement;
		if (root.ValueKind != JsonValueKind.Array)
		{
			throw new InvalidDataException(FileDeviceInventorySource.WRONG_SHAPE_MESSAGE);
		}

		if (root.GetArrayLength() > limits.MaxEntries)
		{
			throw new InvalidDataException(FileDeviceInventorySource.TOO_MANY_ENTRIES_MESSAGE);
		}

		InventoryEntries entries = new();
		foreach (JsonElement element in root.EnumerateArray())
		{
			cancellationToken.ThrowIfCancellationRequested();

			entries.Add(ReadEntry(element, limits));
		}

		return entries.Entries;
	}

	private static JsonDocument Open(ReadOnlyMemory<byte> text)
	{
		try
		{
			return JsonDocument.Parse(text, _options);
		}
		catch (Exception ex) when (ex is JsonException or InvalidOperationException)
		{
			// An InvalidOperationException comes from a member name with a surrogate that has no partner: the parser unescapes the names to look for a repeat.
			throw new InvalidDataException(FileDeviceInventorySource.NOT_VALID_JSON_MESSAGE);
		}
	}

	private static DeviceInventoryEntry ReadEntry(JsonElement element, InventoryLimits limits)
	{
		if (element.ValueKind != JsonValueKind.Object)
		{
			throw new InvalidDataException(FileDeviceInventorySource.WRONG_SHAPE_MESSAGE);
		}

		try
		{
			return ReadMembers(element, limits);
		}
		catch (InvalidOperationException)
		{
			// The parser checks an escape for its hex digits only, so a surrogate with no partner fails where the text is read (a name, a value), with a message that quotes it; the refusal is the fixed one and keeps no inner exception.
			throw new InvalidDataException(FileDeviceInventorySource.NOT_VALID_JSON_MESSAGE);
		}
	}

	private static DeviceInventoryEntry ReadMembers(JsonElement element, InventoryLimits limits)
	{
		InventoryEntryDraft draft = new(limits.MaxFieldChars);
		HashSet<InventoryField> seen = [];
		foreach (JsonProperty property in element.EnumerateObject())
		{
			if (!InventoryEntryDraft.TryFindField(property.Name, out InventoryField field))
			{
				throw new InvalidDataException(FileDeviceInventorySource.WRONG_SHAPE_MESSAGE);
			}

			// The parser refuses the same name twice byte for byte; the names are matched ignoring case, so the same member in another letter case is a repeat as well, and the last one must not win quietly.
			if (!seen.Add(field))
			{
				throw new InvalidDataException(FileDeviceInventorySource.NOT_VALID_JSON_MESSAGE);
			}

			switch (field)
			{
				case InventoryField.Port:
					draft.SetPort(ReadPort(property.Value));
					break;
				case InventoryField.Attributes:
					ReadAttributes(property.Value, draft);
					break;
				default:
					draft.SetText(field, ReadText(property.Value));
					break;
			}
		}

		return draft.Build();
	}

	private static string? ReadText(JsonElement value) => value.ValueKind switch
	{
		JsonValueKind.String => value.GetString(),
		JsonValueKind.Null => null,
		_ => throw new InvalidDataException(FileDeviceInventorySource.WRONG_SHAPE_MESSAGE),
	};

	private static int? ReadPort(JsonElement value) => value.ValueKind switch
	{
		JsonValueKind.Number => value.TryGetInt32(out int port) ? port : throw new InvalidDataException(FileDeviceInventorySource.ENTRY_INVALID_MESSAGE),
		JsonValueKind.Null => null,
		_ => throw new InvalidDataException(FileDeviceInventorySource.WRONG_SHAPE_MESSAGE),
	};

	private static void ReadAttributes(JsonElement value, InventoryEntryDraft draft)
	{
		switch (value.ValueKind)
		{
			case JsonValueKind.Null:
				return;
			case JsonValueKind.Object:
				foreach (JsonProperty attribute in value.EnumerateObject())
				{
					if (attribute.Value.ValueKind != JsonValueKind.String)
					{
						throw new InvalidDataException(FileDeviceInventorySource.WRONG_SHAPE_MESSAGE);
					}

					draft.AddAttribute(attribute.Name, attribute.Value.GetString()!);
				}

				return;
			default:
				throw new InvalidDataException(FileDeviceInventorySource.WRONG_SHAPE_MESSAGE);
		}
	}
}
