// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth
{
	using System;
	using System.Diagnostics.CodeAnalysis;
	using System.Globalization;

	/// <summary>
	/// A guard collection of nullability preconditions.
	/// </summary>
	public static partial class Guard
	{
		/// <summary>
		/// Ensures the argument value is null.
		/// </summary>
		/// <param name="argument">The argument.</param>
		/// <param name="exceptionMessage">The exception message.</param>
		/// <typeparam name="TType">The type.</typeparam>
		/// <returns>An instance of the <see cref="ArgumentInfo{TType}" /> struct.</returns>
		/// <exception cref="ArgumentException">Thrown when the condition is not met.</exception>
		public static ref readonly ArgumentInfo<TType> Null<TType>(in this ArgumentInfo<TType> argument, string? exceptionMessage = null)
			where TType : class?
		{
			if (!argument.HasValue())
			{
				return ref argument;
			}

			const string message = "'{0}' must be null.";
			throw new ArgumentException(exceptionMessage ?? string.Format(CultureInfo.InvariantCulture, message, argument.Name), argument.Name);
		}

		/// <summary>
		/// Ensures the argument value is not null.
		/// </summary>
		/// <param name="argument">The argument.</param>
		/// <param name="exceptionMessage">The exception message.</param>
		/// <typeparam name="TType">The type.</typeparam>
		/// <returns>An instance of the <see cref="ArgumentInfo{TType}" /> struct.</returns>
		/// <exception cref="ArgumentException">Thrown when the condition is not met.</exception>
		public static ref readonly ArgumentInfo<TType> NotNull<TType>(in this ArgumentInfo<TType> argument, string? exceptionMessage = null)
			where TType : class?
		{
			if (argument.HasValue())
			{
				return ref argument;
			}

			const string message = "'{0}' cannot be null.";
			throw new ArgumentException(exceptionMessage ?? string.Format(CultureInfo.InvariantCulture, message, argument.Name), argument.Name);
		}

		/// <summary>
		/// Ensures the argument value not pass the predicate.
		/// </summary>
		/// <param name="argument">The argument.</param>
		/// <param name="condition">The condition that raises the exception.</param>
		/// <param name="ifClause">The function to invoke to create the exception object.</param>
		/// <typeparam name="TType">The type.</typeparam>
		/// <returns>An instance of the <see cref="ArgumentInfo{TType}" /> struct.</returns>
		/// <exception cref="ArgumentException">Thrown when the condition is not met.</exception>
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A null argument keeps failing as it did upstream; a guard would change the exception.")]
		public static ArgumentInfo<TType> ThrowIf<TType>(in this ArgumentInfo<TType> argument, Func<ArgumentInfo<TType>, bool> condition, Func<ArgumentInfo<TType>, Exception> ifClause)
		{
			return condition(argument) ? throw ifClause(argument) : argument;
		}
	}
}
