// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// What the custom status of an entity instance says about the entity. The store reads these fields only, and reads
/// them as the PostgreSQL store does.
/// </summary>
/// <param name="IsReadable">Whether there is no status, or it is JSON. Nothing is known of an entity whose status is not.</param>
/// <param name="Exists">Whether the entity has state.</param>
/// <param name="LockedBy">The holder of the lock of the entity, or <see langword="null"/> when nothing holds it.</param>
/// <param name="HasBacklog">Whether the status has a backlog field at all.</param>
/// <param name="BacklogQueueSize">The number of operations waiting, 0 when the field holds no such number.</param>
internal readonly record struct InMemoryEntityStatus(bool IsReadable, bool Exists, string? LockedBy, bool HasBacklog, int BacklogQueueSize)
{
	// Nine digits always fit an int.
	private const int MAX_BACKLOG_DIGITS = 9;

	/// <summary>Reads the fields of a custom status.</summary>
	/// <param name="customStatus">The status, or <see langword="null"/> when the instance has none.</param>
	/// <returns>What the status says. A status that is valid but no JSON object says nothing.</returns>
	internal static InMemoryEntityStatus Read(string? customStatus)
	{
		InMemoryEntityStatus nothing = new(IsReadable: true, Exists: false, LockedBy: null, HasBacklog: false, BacklogQueueSize: 0);
		if (string.IsNullOrEmpty(customStatus))
		{
			return nothing;
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(customStatus);
			JsonElement status = document.RootElement;
			if (status.ValueKind != JsonValueKind.Object)
			{
				return nothing;
			}

			bool hasBacklog = status.TryGetProperty("backlogQueueSize", out JsonElement backlog);
			return new InMemoryEntityStatus(
				IsReadable: true,
				Exists: status.TryGetProperty("entityExists", out JsonElement exists) && exists.ValueKind == JsonValueKind.True,
				LockedBy: status.TryGetProperty("lockedBy", out JsonElement holder) && holder.ValueKind == JsonValueKind.String ? holder.GetString() : null,
				hasBacklog,
				hasBacklog ? ReadSize(backlog) : 0);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// InvalidOperationException is a string with half of a surrogate pair, which PostgreSQL takes for no JSON either.
			return nothing with { IsReadable = false };
		}
	}

	private static int ReadSize(JsonElement value)
	{
		string? text = value.ValueKind switch
		{
			JsonValueKind.Number => value.GetRawText(),
			JsonValueKind.String => value.GetString(),
			_ => null,
		};

		return text is { Length: > 0 and <= MAX_BACKLOG_DIGITS } && text.All(char.IsAsciiDigit)
			? int.Parse(text, CultureInfo.InvariantCulture)
			: 0;
	}
}
