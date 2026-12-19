// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>How a wait for an external event ended.</summary>
/// <param name="Received"><see langword="true"/> when the event arrived; <see langword="false"/> when the time ran out first.</param>
/// <param name="Payload">The payload as it was raised, in its serialized (JSON) form, or <see langword="null"/> when no event arrived.</param>
public sealed record ExternalEventWait(bool Received, string? Payload);

/// <summary>How a wait for an external event with a typed payload ended.</summary>
/// <typeparam name="T">The type of the payload.</typeparam>
/// <param name="Received"><see langword="true"/> when the event arrived; <see langword="false"/> when the time ran out first.</param>
/// <param name="Value">The deserialized payload, or the default of <typeparamref name="T"/> when no event arrived.</param>
public sealed record ExternalEventWait<T>(bool Received, T? Value);
