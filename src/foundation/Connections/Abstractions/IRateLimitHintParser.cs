// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Reads how long to wait from the rate limit answer of one kind of service.</summary>
public interface IRateLimitHintParser
{
	/// <summary>Gets the connection type that the parser reads.</summary>
	string ConnectionType { get; }

	/// <summary>Reads the delay from an answer.</summary>
	/// <param name="response">The answer of the service.</param>
	/// <param name="now">The current time, for a header that holds a point in time.</param>
	/// <param name="delay">The time to wait, when the answer is a rate limit refusal that says so.</param>
	/// <returns><see langword="true"/> when the answer is a rate limit refusal and <paramref name="delay"/> holds the wait.</returns>
	bool TryGetRetryDelay(HttpResponseMessage response, DateTimeOffset now, out TimeSpan delay);
}
