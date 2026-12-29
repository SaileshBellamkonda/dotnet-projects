// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Reads how long Jira asks to wait after a request it refused for its rate.</summary>
/// <remarks>
/// Jira refuses for the rate with status 429. The delay is that of <c>Retry-After</c>, or else lasts until the time of <c>X-RateLimit-Reset</c>,
/// which is written as ISO 8601, or else is one minute. A server error can carry <c>Retry-After</c> too; it is not read, because the request may
/// have done something and the connection would send it again.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class JiraRateLimitHintParser : IRateLimitHintParser
{
	private const string RESET_HEADER = "X-RateLimit-Reset";

	private static readonly TimeSpan _defaultDelay = TimeSpan.FromMinutes(1);

	/// <inheritdoc />
	public string ConnectionType => JiraConnectionType.NAME;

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

	private static TimeSpan? UntilReset(HttpResponseMessage response, DateTimeOffset now)
		=> response.Headers.TryGetValues(RESET_HEADER, out IEnumerable<string>? values)
			&& DateTimeOffset.TryParse(values.FirstOrDefault(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset reset)
				? reset - now
				: null;
}
