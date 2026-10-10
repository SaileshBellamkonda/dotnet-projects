// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// A <see cref="LogEventRange"/> that carries an extra fact about the block, the way a library derives from the record.
/// </summary>
/// <param name="Area">The name of the area that owns the block.</param>
/// <param name="First">The first event id of the block.</param>
/// <param name="Last">The last event id of the block, inclusive.</param>
/// <param name="Extra">The extra fact, here the owner of the block.</param>
internal sealed record DerivedLogEventRange(string Area, int First, int Last, string Extra) : LogEventRange(Area, First, Last);
