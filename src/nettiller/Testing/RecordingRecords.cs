// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>What a recording seam of <see cref="RecordingSinks"/> answers.</summary>
public enum RecordingVerdict
{
	/// <summary>Allow, approve or let through.</summary>
	Allow = 0,

	/// <summary>Refuse.</summary>
	Deny = 1,

	/// <summary>Ask for approval, for a policy or a write gate; a hook or a guard refuses.</summary>
	RequireApproval = 2,

	/// <summary>Throw, as a seam that is broken does.</summary>
	Throw = 3,
}

/// <summary>One log entry.</summary>
/// <param name="Category">The category of the logger.</param>
/// <param name="Level">The level.</param>
/// <param name="EventId">The number of the event.</param>
/// <param name="Text">The rendered message, followed by the type of an exception; never an object.</param>
public sealed record RecordedLogEntry(string Category, LogLevel Level, int EventId, string Text);

/// <summary>One span.</summary>
/// <param name="Name">The name of the span.</param>
/// <param name="Tags">Its attributes.</param>
public sealed record RecordedActivity(string Name, IReadOnlyDictionary<string, object?> Tags);

/// <summary>One measurement.</summary>
/// <param name="Instrument">The name of the instrument.</param>
/// <param name="Value">The value.</param>
/// <param name="Tags">Its tags.</param>
public sealed record RecordedMeasurement(string Instrument, double Value, IReadOnlyDictionary<string, object?> Tags);

/// <summary>One call of a command policy.</summary>
/// <param name="Operation">The operation that was judged.</param>
/// <param name="Texts">The texts that were judged.</param>
public sealed record RecordedPolicyCall(PolicyContext Operation, IReadOnlyList<string> Texts);
