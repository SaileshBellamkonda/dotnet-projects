// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// One message that a replay was sent and that its recording does not hold.
/// </summary>
/// <param name="Operation">The name of the operation.</param>
/// <param name="Correlation">The correlation of the message with its secrets masked, or <see langword="null"/>.</param>
/// <param name="Expected">The recorded request nearest to the message, or an empty text when the recording holds none for the operation.</param>
/// <param name="Actual">The message that was sent, redacted and masked. Both texts are cut to a few hundred characters.</param>
[Experimental("GBNP0003", Message = "Typed message replay is experimental: no protocol package uses it yet and it may change in a minor release.")]
public sealed record MessageReplayMismatch(string Operation, string? Correlation, string Expected, string Actual);
