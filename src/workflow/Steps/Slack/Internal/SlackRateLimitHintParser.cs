// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>Reads how long Slack asks to wait after a request it refused for its rate.</summary>
/// <remarks>Slack refuses for the rate with status 429. Any other answer gives no delay, so that an accepted write is not sent again.</remarks>
internal sealed class SlackRateLimitHintParser : IRateLimitHintParser
{
	/// <inheritdoc />
	public string ConnectionType => SlackConnectionType.NAME;

	/// <inheritdoc />
	public bool TryGetRetryDelay(HttpResponseMessage response, DateTimeOffset now, out TimeSpan delay)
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
