// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

/// <summary>
/// Converts the raw value returned by a scalar command into the requested CLR type.
/// </summary>
internal static class PostgreSqlScalar
{
	/// <summary>
	/// Converts a scalar command result to <typeparamref name="T"/>.
	/// </summary>
	/// <typeparam name="T">The requested CLR type.</typeparam>
	/// <param name="value">The value returned by the command, or <see langword="null"/> when the result set was empty.</param>
	/// <returns>
	/// The converted value, or <see langword="default"/> when <paramref name="value"/> is <see langword="null"/> or <see cref="DBNull"/>
	/// (a SQL NULL), whether <typeparamref name="T"/> is nullable or not.
	/// </returns>
	/// <exception cref="InvalidCastException">Thrown when <paramref name="value"/> has no conversion to <typeparamref name="T"/>.</exception>
	/// <exception cref="OverflowException">Thrown when <paramref name="value"/> is a number that does not fit <typeparamref name="T"/>.</exception>
	/// <remarks>
	/// <para>
	/// A value that already is a <typeparamref name="T"/> is returned as it is. Otherwise a value that implements <see cref="IConvertible"/> is
	/// converted with the invariant culture to <typeparamref name="T"/>, or to its underlying type when <typeparamref name="T"/> is a
	/// <see cref="Nullable{T}"/>; this covers a server numeric type that differs from the requested one, such as the <see cref="long"/> that
	/// <c>count(*)</c> returns when <typeparamref name="T"/> is <see cref="int"/>.
	/// </para>
	/// </remarks>
	internal static T? Convert<T>(object? value)
	{
		if (value is null or DBNull)
		{
			return default;
		}

		if (value is T exact)
		{
			return exact;
		}

		Type targetType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
		if (value is IConvertible)
		{
			return (T)System.Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
		}

		throw new InvalidCastException($"Unable to cast object of type '{value.GetType()}' to type '{typeof(T)}'.");
	}
}
