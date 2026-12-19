// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // typed messages are experimental

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Decides whether a message that was sent is the message that a recording holds.
/// </summary>
[Experimental("GBNP0003", Message = "Typed message replay is experimental: no protocol package uses it yet and it may change in a minor release.")]
public interface IPayloadMatcher
{
	/// <summary>Compares a recorded message with one that was sent.</summary>
	/// <param name="recorded">The message of the recording. Its secrets are masked, and its format is that of <paramref name="actual"/>: a recording keeps no format.</param>
	/// <param name="actual">The message that was sent.</param>
	/// <returns><see langword="true"/> when the two are the same message. A payload that cannot be read is not the same as any other; an implementation does not throw for it.</returns>
	bool Matches(OperationPayload recorded, OperationPayload actual);
}
