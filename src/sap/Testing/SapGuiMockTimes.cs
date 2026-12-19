// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// How often <see cref="SapGuiMock.Verify"/> expects an action.
/// </summary>
public sealed class SapGuiMockTimes
{
	private readonly int _minimum;
	private readonly int _maximum;

	private SapGuiMockTimes(int minimum, int maximum, string description)
	{
		_minimum = minimum;
		_maximum = maximum;
		Description = description;
	}

	/// <summary>Gets the expectation that the action never happened.</summary>
	/// <value>Zero times.</value>
	public static SapGuiMockTimes Never { get; } = new(0, 0, "never");

	/// <summary>Gets the expectation that the action happened exactly once.</summary>
	/// <value>One time.</value>
	public static SapGuiMockTimes Once { get; } = new(1, 1, "once");

	/// <summary>Gets the expectation that the action happened.</summary>
	/// <value>One or more times.</value>
	public static SapGuiMockTimes AtLeastOnce { get; } = new(1, int.MaxValue, "at least once");

	private string Description { get; }

	/// <summary>Expects an exact number of actions.</summary>
	/// <param name="count">The number; not negative.</param>
	/// <returns>The expectation.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="count"/> is negative.</exception>
	public static SapGuiMockTimes Exactly(int count)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(count);
		return new SapGuiMockTimes(count, count, string.Create(CultureInfo.InvariantCulture, $"exactly {count} times"));
	}

	/// <summary>Returns the expectation as text.</summary>
	/// <returns>The description, for example <c>once</c>.</returns>
	public override string ToString() => Description;

	internal bool Allows(int count) => count >= _minimum && count <= _maximum;
}
