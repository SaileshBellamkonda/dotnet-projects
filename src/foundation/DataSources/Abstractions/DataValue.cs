// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>
/// The value of one cell. It holds one of the kinds of <see cref="DataValueType"/> and nothing else, and is read only as
/// that kind. The default value is <see cref="Empty"/>.
/// </summary>
public readonly record struct DataValue
{
	private readonly object? _value;

	private DataValue(DataValueType type, object value)
	{
		Type = type;
		_value = value;
	}

	/// <summary>Gets the cell with no value.</summary>
	/// <value>The default value.</value>
	public static DataValue Empty => default;

	/// <summary>Gets the kind of the value.</summary>
	/// <value>The kind.</value>
	public DataValueType Type { get; }

	/// <summary>Makes a cell that holds a text.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The cell.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is <see langword="null"/>.</exception>
	public static DataValue FromText(string value)
	{
		ArgumentNullException.ThrowIfNull(value);
		return new DataValue(DataValueType.Text, value);
	}

	/// <summary>Makes a cell that holds a whole number.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The cell.</returns>
	public static DataValue FromInteger(long value) => new(DataValueType.Integer, value);

	/// <summary>Makes a cell that holds a number.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The cell.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="value"/> is not finite.</exception>
	public static DataValue FromNumber(double value)
	{
		if (!double.IsFinite(value))
		{
			throw new ArgumentOutOfRangeException(nameof(value), value, "A cell holds a finite number.");
		}

		return new DataValue(DataValueType.Number, value);
	}

	/// <summary>Makes a cell that holds true or false.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The cell.</returns>
	public static DataValue FromBoolean(bool value) => new(DataValueType.Boolean, value);

	/// <summary>Makes a cell that holds a point in time.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The cell.</returns>
	public static DataValue FromInstant(DateTimeOffset value) => new(DataValueType.Instant, value);

	/// <summary>Makes a cell that holds a length of time.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The cell.</returns>
	public static DataValue FromDuration(TimeSpan value) => new(DataValueType.Duration, value);

	/// <summary>Gets the value of a cell that holds a text.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the cell holds another kind.</exception>
	public string GetText() => (string)Read(DataValueType.Text);

	/// <summary>Gets the value of a cell that holds a whole number.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the cell holds another kind.</exception>
	public long GetInteger() => (long)Read(DataValueType.Integer);

	/// <summary>Gets the value of a cell that holds a number.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the cell holds another kind.</exception>
	public double GetNumber() => (double)Read(DataValueType.Number);

	/// <summary>Gets the value of a cell that holds true or false.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the cell holds another kind.</exception>
	public bool GetBoolean() => (bool)Read(DataValueType.Boolean);

	/// <summary>Gets the value of a cell that holds a point in time.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the cell holds another kind.</exception>
	public DateTimeOffset GetInstant() => (DateTimeOffset)Read(DataValueType.Instant);

	/// <summary>Gets the value of a cell that holds a length of time.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the cell holds another kind.</exception>
	public TimeSpan GetDuration() => (TimeSpan)Read(DataValueType.Duration);

	private object Read(DataValueType expected)
		=> Type == expected ? _value! : throw new InvalidOperationException($"The cell holds {Type}, not {expected}.");
}
