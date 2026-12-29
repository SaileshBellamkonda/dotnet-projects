// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Reads a refusal for the rate, which the Bot Connector service and a webhook answer in the same way.</summary>
internal static class TeamsRateLimit
{
	/// <summary>Reads how long a refused request is to wait.</summary>
	/// <param name="response">The answer.</param>
	/// <param name="now">The time that a delay given as a date is counted from.</param>
	/// <param name="delay">The delay.</param>
	/// <returns><see langword="true"/> for a status 429 that names a delay, and for nothing else.</returns>
	public static bool TryGetRetryDelay(HttpResponseMessage response, DateTimeOffset now, out TimeSpan delay)
	{
		ArgumentNullException.ThrowIfNull(response);

		delay = TimeSpan.Zero;
		if (response.StatusCode != HttpStatusCode.TooManyRequests || response.Headers.RetryAfter is not { } header)
		{
			return false;
		}

		if ((header.Delta ?? (header.Date - now)) is not { } asked)
		{
			return false;
		}

		delay = asked > TimeSpan.Zero ? asked : TimeSpan.Zero;
		return true;
	}
}
