// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Takes the secrets of one connection out of a text.</summary>
public interface IConnectionRedaction
{
	/// <summary>Replaces every known secret, as is or percent encoded, with <c>[redacted]</c>.</summary>
	/// <param name="text">A text of a service, which a step runs through this before it returns or reports it.</param>
	/// <returns>The text without the secrets. A value that the service transformed in another way is not found.</returns>
	string Redact(string text);
}
