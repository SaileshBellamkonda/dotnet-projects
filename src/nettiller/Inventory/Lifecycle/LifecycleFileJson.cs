// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Unicode;

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Reads the JSON form of a lifecycle file: an array of objects.
/// </summary>
/// <remarks>
/// <para>
/// Bad syntax, a comment, a trailing comma, a root that is not an array and a member that is unknown or repeated, ignoring case, fail the file. An item that is not an object and a member of the wrong type cost only their row.
/// </para>
/// </remarks>
internal static class LifecycleFileJson
{
	private static readonly JsonDocumentOptions _options = new()
	{
		AllowTrailingCommas = false,
		CommentHandling = JsonCommentHandling.Disallow,
		AllowDuplicateProperties = false,
	};

	/// <summary>Reads the rows of a JSON lifecycle file.</summary>
	/// <param name="text">The bytes of the file, without a byte order mark and not blank.</param>
	/// <param name="rows">Receives the rows.</param>
	/// <param name="cancellationToken">A token to observe between rows.</param>
	/// <exception cref="InvalidDataException">The file is over a limit or is not valid; the message is fixed text.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	internal static void Read(ReadOnlyMemory<byte> text, LifecycleFileRows rows, CancellationToken cancellationToken)
	{
		if (!Utf8.IsValid(text.Span))
		{
			throw Invalid();
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(text, _options);
			JsonElement root = document.RootElement;
			if (root.ValueKind != JsonValueKind.Array)
			{
				throw Invalid();
			}

			rows.RequireAtMost(root.GetArrayLength());
			foreach (JsonElement item in root.EnumerateArray())
			{
				cancellationToken.ThrowIfCancellationRequested();

				ReadItem(item, rows);
			}
		}
		catch (Exception ex) when (ex is JsonException or InvalidOperationException)
		{
			// An InvalidOperationException comes from an escape that names no character (a surrogate without its partner). Neither message is passed on, because both can quote the file.
			throw Invalid();
		}
	}

	private static void ReadItem(JsonElement item, LifecycleFileRows rows)
	{
		if (item.ValueKind != JsonValueKind.Object)
		{
			rows.Skip(SkippedLifecycleRowReason.Unreadable);
			return;
		}

		RequireKnownMembers(item, rows);

		LifecycleFileRow row;
		try
		{
			row = item.Deserialize(LifecycleFileJsonContext.Default.LifecycleFileRow)!;
		}
		catch (JsonException)
		{
			// The members are known and stand once each, so what is left to fail is the type of a value.
			rows.Skip(SkippedLifecycleRowReason.InvalidField);
			return;
		}

		rows.Add(row);
	}

	// Checked before the values are read, so that an unknown member fails the file even when another member of its row has the wrong type.
	private static void RequireKnownMembers(JsonElement item, LifecycleFileRows rows)
	{
		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		foreach (JsonProperty member in item.EnumerateObject())
		{
			if (!LifecycleFileRow.Members.Contains(member.Name, StringComparer.OrdinalIgnoreCase) || !seen.Add(member.Name))
			{
				throw Invalid();
			}

			if (member.Value.ValueKind == JsonValueKind.String)
			{
				rows.RequireShortEnough(member.Value.GetString()!.Length);
			}
		}
	}

	private static InvalidDataException Invalid() => new(FileDeviceLifecycleSource.INVALID_FILE_MESSAGE);
}
