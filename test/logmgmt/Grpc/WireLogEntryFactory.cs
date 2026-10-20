// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using WireLogEntry = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt;

/// <summary>Builds wire-format log entries for the gRPC service tests.</summary>
internal static class WireLogEntryFactory
{
	/// <summary>The application id every entry built by <see cref="Valid"/> carries.</summary>
	public static readonly Guid ApplicationId = Guid.Parse("a1b2c3d4-e5f6-7890-abcd-ef1234567890");

	/// <summary>Builds an entry that satisfies every constraint the log store enforces.</summary>
	/// <param name="message">The message text.</param>
	/// <param name="level">The wire severity level.</param>
	/// <returns>A valid <see cref="WireLogEntry"/>.</returns>
	public static WireLogEntry Valid(string message = "hello", LogEntryLevel level = LogEntryLevel.Information) => new()
	{
		ApplicationId = ApplicationId.ToString(),
		Timestamp = Timestamp.FromDateTimeOffset(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero)),
		Level = level,
		Message = message
	};

	/// <summary>Builds <paramref name="count"/> valid entries whose messages are their zero-based position.</summary>
	/// <param name="count">The number of entries.</param>
	/// <returns>The entries, in order.</returns>
	public static List<WireLogEntry> ValidRange(int count)
	{
		List<WireLogEntry> entries = new(count);
		for (int index = 0; index < count; index++)
		{
			entries.Add(Valid($"entry-{index}"));
		}

		return entries;
	}

	/// <summary>Builds an entry that is valid except for one field, selected by name.</summary>
	/// <param name="field">One of <c>ApplicationId</c>, <c>ApplicationIdEmpty</c>, <c>ApplicationIdZero</c>, <c>Timestamp</c>, <c>TimestampOutOfRange</c>, <c>Message</c>, <c>Level</c>, <c>TraceId</c> or <c>SpanId</c>.</param>
	/// <returns>The invalid <see cref="WireLogEntry"/>.</returns>
	public static WireLogEntry Invalid(string field)
	{
		WireLogEntry entry = Valid();
		switch (field)
		{
			case "ApplicationId":
				entry.ApplicationId = "not-a-guid";
				break;
			case "ApplicationIdEmpty":
				entry.ApplicationId = string.Empty;
				break;
			case "ApplicationIdZero":
				entry.ApplicationId = Guid.Empty.ToString();
				break;
			case "Timestamp":
				entry.Timestamp = null;
				break;
			case "TimestampOutOfRange":
				entry.Timestamp = new Timestamp { Seconds = long.MaxValue };
				break;
			case "Message":
				entry.Message = string.Empty;
				break;
			case "Level":
				entry.Level = (LogEntryLevel)7;
				break;
			case "TraceId":
				entry.TraceId = new string('a', 128);
				break;
			case "SpanId":
				entry.SpanId = new string('b', 64);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown field selector.");
		}

		return entry;
	}
}
