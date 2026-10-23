// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// One entry recorded by <see cref="RecordingLogger"/>.
/// </summary>
/// <param name="Level">The level.</param>
/// <param name="EventId">The event id.</param>
/// <param name="EventName">The event name.</param>
/// <param name="Message">The formatted message.</param>
/// <param name="State">The structured values of the message.</param>
/// <param name="Exception">The exception that was passed, if any.</param>
internal sealed record LoggedEvent(LogLevel Level, int EventId, string? EventName, string Message, IReadOnlyDictionary<string, object?> State, Exception? Exception);
