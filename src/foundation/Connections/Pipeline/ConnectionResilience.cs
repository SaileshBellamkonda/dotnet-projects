// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Pipeline;

/// <summary>The time limits, retries and rate of a connection, read at host start and when a client is built.</summary>
/// <param name="Timeout">The time one request may take, its attempts and the waits between them included.</param>
/// <param name="AttemptTimeout">The time one attempt may take.</param>
/// <param name="MaxRetries">The most times that a request is sent again.</param>
/// <param name="Delay">The wait before the first retry, which doubles for each one after it.</param>
/// <param name="PermitsPerSecond">The most requests a second, or <see langword="null"/> when there is no rate limit.</param>
/// <param name="Burst">The requests that may be sent at once within the rate.</param>
internal sealed record ConnectionResilience(TimeSpan Timeout, TimeSpan AttemptTimeout, int MaxRetries, TimeSpan Delay, double? PermitsPerSecond, int Burst)
{
	private const int MOST_RETRIES = 10;
	private const int MOST_PERMITS = 1_000_000;

	private static readonly TimeSpan s_shortest = TimeSpan.FromMilliseconds(10);
	private static readonly TimeSpan s_longest = TimeSpan.FromDays(1);
	private static readonly string[] s_retryKeys = ["Retry:AttemptTimeout", "Retry:Delay", "Retry:MaxRetries"];
	private static readonly string[] s_rateKeys = ["RateLimit:Burst", "RateLimit:PermitsPerSecond"];

	/// <summary>Brings the time limit of one request into the range that can be applied.</summary>
	/// <param name="value">The time limit that was asked for.</param>
	/// <returns>The time limit.</returns>
	public static TimeSpan Bounded(TimeSpan value) => value < s_shortest ? s_shortest : value > s_longest ? s_longest : value;

	/// <summary>Reads the settings of a connection.</summary>
	/// <param name="connection">The connection.</param>
	/// <returns>The values, each with its default when the setting is not there.</returns>
	/// <exception cref="InvalidOperationException">Thrown when a setting is unknown or its value cannot be used.</exception>
	public static ConnectionResilience Read(ConnectionDefinition connection)
	{
		RefuseUnknown(connection, "Timeout", []);
		RefuseUnknown(connection, "Retry", s_retryKeys);
		RefuseUnknown(connection, "RateLimit", s_rateKeys);

		double? rate = null;
		if (connection.GetOptional("RateLimit:PermitsPerSecond") is { } permits)
		{
			rate = double.TryParse(permits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double parsed) && parsed is > 0 and <= MOST_PERMITS
				? parsed
				: throw Bad(connection, "RateLimit:PermitsPerSecond", "a number above zero");
		}

		if (rate is null && connection.GetOptional("RateLimit:Burst") is not null)
		{
			throw Bad(connection, "RateLimit:Burst", "used without 'RateLimit:PermitsPerSecond'");
		}

		return new ConnectionResilience(
			Time(connection, "Timeout", TimeSpan.FromSeconds(100), s_shortest),
			Time(connection, "Retry:AttemptTimeout", TimeSpan.FromSeconds(30), s_shortest),
			Count(connection, "Retry:MaxRetries", 3, 0, MOST_RETRIES),
			Time(connection, "Retry:Delay", TimeSpan.FromSeconds(1), TimeSpan.Zero),
			rate,
			Count(connection, "RateLimit:Burst", (int)Math.Ceiling(rate ?? 1), 1, MOST_PERMITS));
	}

	// A misspelled key would leave the default in force without a word
	private static void RefuseUnknown(ConnectionDefinition connection, string section, string[] known)
	{
		bool unknown = connection.Settings.Keys.Any(key =>
			(key.StartsWith(section + ":", StringComparison.OrdinalIgnoreCase) && !known.Contains(key, StringComparer.OrdinalIgnoreCase))
			|| (known.Length > 0 && key.Equals(section, StringComparison.OrdinalIgnoreCase)));
		if (unknown)
		{
			throw new InvalidOperationException($"The setting '{section}' of the connection '{connection.Name}' has a value or a key that is not known.");
		}
	}

	private static TimeSpan Time(ConnectionDefinition connection, string key, TimeSpan fallback, TimeSpan shortest)
	{
		if (connection.GetOptional(key) is not { } setting)
		{
			return fallback;
		}

		return TimeSpan.TryParse(setting, CultureInfo.InvariantCulture, out TimeSpan value) && value >= shortest && value <= s_longest
			? value
			: throw Bad(connection, key, "a time span within a day");
	}

	private static int Count(ConnectionDefinition connection, string key, int fallback, int least, int most)
	{
		if (connection.GetOptional(key) is not { } setting)
		{
			return fallback;
		}

		return int.TryParse(setting, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value >= least && value <= most
			? value
			: throw Bad(connection, key, string.Create(CultureInfo.InvariantCulture, $"a whole number from {least} to {most}"));
	}

	private static InvalidOperationException Bad(ConnectionDefinition connection, string key, string expected) =>
		new($"The setting '{key}' of the connection '{connection.Name}' is not {expected}.");
}
