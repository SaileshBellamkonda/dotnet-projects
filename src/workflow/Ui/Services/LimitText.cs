// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>The words and entries of the limit and fairness screens.</summary>
internal static class LimitText
{
	/// <summary>What the screens say when the hub serves no limit routes.</summary>
	public const string FEATURE_OFF = "This task hub offers no limits: its store enforces none, or the API host has not mapped the limit routes.";

	/// <summary>What a field for a fairness key says about it.</summary>
	public const string KEY_NOTE = "A tenant id that shares step starts. It is stored in clear text, so use a neutral id, not a customer name.";

	/// <summary>What the weight field says about the reach of a weight.</summary>
	public const string WEIGHT_NOTE = "Weights share step starts between tenants, not running time. The running cap limits how many worker slots a tenant holds.";

	/// <summary>Describes the rate of a limit.</summary>
	/// <param name="definition">The limit.</param>
	/// <returns>The rate in words, or an empty text for a limit without one.</returns>
	public static string Rate(WorkflowLimitDefinitionModel definition)
	{
		ArgumentNullException.ThrowIfNull(definition);

		if (definition is not { RatePermits: { } permits, RatePeriod: { } period })
		{
			return string.Empty;
		}

		string rate = string.Create(CultureInfo.InvariantCulture, $"{permits} per {period:c}");

		return definition.Burst > 1 ? string.Create(CultureInfo.InvariantCulture, $"{rate}, burst {definition.Burst}") : rate;
	}

	/// <summary>Reads an optional whole number of at least one.</summary>
	/// <param name="text">What was typed.</param>
	/// <param name="count">The number, or <see langword="null"/> for an empty entry.</param>
	/// <returns><see langword="false"/> for anything else.</returns>
	public static bool TryReadCount(string? text, out int? count)
	{
		count = null;

		if (string.IsNullOrWhiteSpace(text))
		{
			return true;
		}

		if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int read) || read < 1)
		{
			return false;
		}

		count = read;
		return true;
	}

	/// <summary>Reads an optional duration written in full, as a bare number would be read as days.</summary>
	/// <param name="text">What was typed.</param>
	/// <param name="period">The duration, or <see langword="null"/> for an empty entry.</param>
	/// <returns><see langword="false"/> for anything else.</returns>
	public static bool TryReadPeriod(string? text, out TimeSpan? period)
	{
		period = null;

		if (string.IsNullOrWhiteSpace(text))
		{
			return true;
		}

		if (!TimeSpan.TryParseExact(text.Trim(), "c", CultureInfo.InvariantCulture, out TimeSpan read) || !text.Contains(':', StringComparison.Ordinal))
		{
			return false;
		}

		period = read;
		return true;
	}

	/// <summary>Gives a stored instant, which the store keeps in UTC, as the screens take one.</summary>
	/// <param name="instant">The instant.</param>
	/// <returns>The instant, or <see langword="null"/>.</returns>
	public static DateTimeOffset? Instant(DateTime? instant)
		=> instant is { } value ? new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)) : null;
}
