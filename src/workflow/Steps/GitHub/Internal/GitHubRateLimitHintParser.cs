// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>Reads how long GitHub asks to wait after a request it refused for its rate.</summary>
/// <remarks>
/// GitHub refuses for the rate with status 403 or 429. The delay is that of <c>Retry-After</c>, or else lasts until the time of
/// <c>x-ratelimit-reset</c> when <c>x-ratelimit-remaining</c> is 0. A 429 with neither waits one minute, as GitHub asks. A 403 with neither is a
/// refusal of rights, not of the rate.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class GitHubRateLimitHintParser : IRateLimitHintParser
{
	private const string REMAINING_HEADER = "x-ratelimit-remaining";

	private const string RESET_HEADER = "x-ratelimit-reset";

	/// <summary>The delay of a refusal for the rate that names none.</summary>
	public static readonly TimeSpan DefaultDelay = TimeSpan.FromMinutes(1);

	/// <inheritdoc />
	public string ConnectionType => GitHubConnectionType.NAME;

	/// <inheritdoc />
	public bool TryGetRetryDelay(HttpResponseMessage response, DateTimeOffset now, out TimeSpan delay)
	{
		ArgumentNullException.ThrowIfNull(response);

		delay = TimeSpan.Zero;
		if (response.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests))
		{
			return false;
		}

		TimeSpan? asked = response.Headers.RetryAfter is { } header ? header.Delta ?? (header.Date - now) : null;
		if (asked is null && Number(response, REMAINING_HEADER) == 0)
		{
			asked = UntilReset(response, now);
		}

		if (asked is null && response.StatusCode == HttpStatusCode.TooManyRequests)
		{
			asked = DefaultDelay;
		}

		if (asked is not { } wait)
		{
			return false;
		}

		delay = wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
		return true;
	}

	// The reset is in seconds since 1970. A limit that is used up without a readable one still refuses for the rate.
	private static TimeSpan UntilReset(HttpResponseMessage response, DateTimeOffset now)
		=> Number(response, RESET_HEADER) is { } seconds && seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
			? DateTimeOffset.FromUnixTimeSeconds(seconds) - now
			: DefaultDelay;

	private static long? Number(HttpResponseMessage response, string name)
		=> response.Headers.TryGetValues(name, out IEnumerable<string>? values)
			&& long.TryParse(values.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out long number)
				? number
				: null;
}
