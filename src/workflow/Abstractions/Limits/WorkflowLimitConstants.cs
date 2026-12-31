// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Limits;

/// <summary>
/// The lengths, ranges and intervals of step limits and fairness, and the checks on names and keys.
/// </summary>
/// <remarks>
/// Shared by everything that accepts a limit or a key, so that stores, the engine and the host that takes them over HTTP
/// draw the line in the same place. Lengths count UTF-16 characters.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
public static class WorkflowLimitConstants
{
	/// <summary>The most characters the name of a limit has.</summary>
	public const int MAX_LIMIT_NAME_LENGTH = 128;

	/// <summary>The most characters the key of a limit has.</summary>
	public const int MAX_LIMIT_KEY_LENGTH = 200;

	/// <summary>The most characters a fairness key has.</summary>
	public const int MAX_FAIRNESS_KEY_LENGTH = 200;

	/// <summary>The smallest weight of a fairness key, which is also the weight of a hub that sets none.</summary>
	public const int MIN_WEIGHT = 1;

	/// <summary>The largest weight of a fairness key.</summary>
	public const int MAX_WEIGHT = 1000;

	/// <summary>What the tag of a queued step grows by at weight one; a key of weight <c>w</c> grows by this divided by <c>w</c>.</summary>
	public const int TAG_SCALE = 1_000_000;

	/// <summary>The most fairness keys one usage read returns.</summary>
	public const int MAX_FAIRNESS_USAGE_KEYS = 100;

	/// <summary>Gets how far ahead of now admission reserves the start times of a rate limit.</summary>
	/// <value>Five seconds.</value>
	public static TimeSpan RateHorizon { get; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets how often waiting steps are admitted again as a backstop, see <see cref="Store.IWorkflowLimitStore.AdmitWaitingStepsAsync"/>.</summary>
	/// <value>Thirty seconds.</value>
	public static TimeSpan BackstopInterval { get; } = TimeSpan.FromSeconds(30);

	/// <summary>Refuses a text that cannot be the name of a limit.</summary>
	/// <param name="name">The name.</param>
	/// <param name="paramName">The name of the argument, filled in by the compiler.</param>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, blank or longer than <see cref="MAX_LIMIT_NAME_LENGTH"/>.</exception>
	public static void ValidateLimitName([NotNull] string? name, [CallerArgumentExpression(nameof(name))] string? paramName = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name, paramName);
		ThrowIfTooLong(name, MAX_LIMIT_NAME_LENGTH, paramName);
	}

	/// <summary>Refuses a text that cannot be the key of a limit.</summary>
	/// <remarks>A limit without a key names none, rather than a blank one.</remarks>
	/// <param name="key">The key.</param>
	/// <param name="paramName">The name of the argument, filled in by the compiler.</param>
	/// <exception cref="ArgumentException"><paramref name="key"/> is <see langword="null"/>, blank or longer than <see cref="MAX_LIMIT_KEY_LENGTH"/>.</exception>
	public static void ValidateLimitKey([NotNull] string? key, [CallerArgumentExpression(nameof(key))] string? paramName = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key, paramName);
		ThrowIfTooLong(key, MAX_LIMIT_KEY_LENGTH, paramName);
	}

	/// <summary>Refuses a text that cannot be a fairness key.</summary>
	/// <remarks>The empty string is the key of work that has none, and is accepted.</remarks>
	/// <param name="key">The key.</param>
	/// <param name="paramName">The name of the argument, filled in by the compiler.</param>
	/// <exception cref="ArgumentException"><paramref name="key"/> is <see langword="null"/> or longer than <see cref="MAX_FAIRNESS_KEY_LENGTH"/>.</exception>
	public static void ValidateFairnessKey([NotNull] string? key, [CallerArgumentExpression(nameof(key))] string? paramName = null)
	{
		ArgumentNullException.ThrowIfNull(key, paramName);
		ThrowIfTooLong(key, MAX_FAIRNESS_KEY_LENGTH, paramName);
	}

	internal static void ValidateWeight(int weight, string paramName)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(weight, MIN_WEIGHT, paramName);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(weight, MAX_WEIGHT, paramName);
	}

	internal static void ValidateCap(int? cap, string paramName)
	{
		if (cap is int value)
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value, paramName);
		}
	}

	// The message leaves the text out: an over-long value would bloat it.
	private static void ThrowIfTooLong(string text, int maxLength, string? paramName)
	{
		if (text.Length > maxLength)
		{
			throw new ArgumentException($"The value has more than {maxLength} characters.", paramName);
		}
	}
}
