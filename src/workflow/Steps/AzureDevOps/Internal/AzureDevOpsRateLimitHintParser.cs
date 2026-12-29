// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>Reads how long Azure DevOps asks to wait after a request it refused for its rate.</summary>
/// <remarks>
/// Azure DevOps refuses for the rate with status 429. The delay is that of <c>Retry-After</c>, or else lasts until the time of
/// <c>X-RateLimit-Reset</c>, or else is one minute. A request that Azure DevOps only delayed is accepted and can carry <c>Retry-After</c> too; it
/// is not read, because the connection would send the request again.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class AzureDevOpsRateLimitHintParser : IRateLimitHintParser
{
	private const string RESET_HEADER = "X-RateLimit-Reset";

	private static readonly TimeSpan _defaultDelay = TimeSpan.FromMinutes(1);

	/// <inheritdoc />
	public string ConnectionType => AzureDevOpsConnectionType.NAME;

	/// <inheritdoc />
	public bool TryGetRetryDelay(HttpResponseMessage response, DateTimeOffset now, out TimeSpan delay)
	{
		ArgumentNullException.ThrowIfNull(response);

		delay = TimeSpan.Zero;
		if (response.StatusCode != HttpStatusCode.TooManyRequests)
		{
			return false;
		}

		TimeSpan? asked = response.Headers.RetryAfter is { } header ? header.Delta ?? (header.Date - now) : null;
		TimeSpan wait = asked ?? UntilReset(response, now) ?? _defaultDelay;
		delay = wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
		return true;
	}

	// The reset is in seconds since 1970
	private static TimeSpan? UntilReset(HttpResponseMessage response, DateTimeOffset now)
		=> response.Headers.TryGetValues(RESET_HEADER, out IEnumerable<string>? values)
			&& long.TryParse(values.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out long seconds)
			&& seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
				? DateTimeOffset.FromUnixTimeSeconds(seconds) - now
				: null;
}
