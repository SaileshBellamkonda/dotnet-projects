// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// Creates the exceptions of the engine, so that every failure carries an error type.
/// </summary>
internal static class JmesPathErrors
{
	/// <summary>
	/// Creates the error of an expression that is not well formed.
	/// </summary>
	/// <param name="message">What is wrong, without the position.</param>
	/// <param name="position">The zero-based index of the offending character.</param>
	/// <param name="innerException">The exception that caused this one, if any.</param>
	/// <returns>The exception.</returns>
	public static JmesPathException Syntax(string message, int position, Exception? innerException = null)
		=> Create(JmesPathErrorType.Syntax, At(message, position), position, innerException);

	/// <summary>
	/// Creates the error of a call of a function the engine does not have.
	/// </summary>
	/// <param name="name">The function name.</param>
	/// <param name="position">The zero-based index of the call.</param>
	/// <returns>The exception.</returns>
	public static JmesPathException UnknownFunction(string name, int position)
		=> Create(JmesPathErrorType.UnknownFunction, At($"There is no function '{name}'.", position), position);

	/// <summary>
	/// Creates the error of a function called with the wrong number of arguments.
	/// </summary>
	/// <param name="message">What is wrong, without the position.</param>
	/// <param name="position">The zero-based index of the call.</param>
	/// <returns>The exception.</returns>
	public static JmesPathException InvalidArity(string message, int position)
		=> Create(JmesPathErrorType.InvalidArity, At(message, position), position);

	/// <summary>
	/// Creates the error of an expression or an evaluation that exceeds a limit.
	/// </summary>
	/// <param name="message">Which limit is exceeded.</param>
	/// <param name="innerException">The exception that caused this one, if any.</param>
	/// <returns>The exception.</returns>
	public static JmesPathException Limit(string message, Exception? innerException = null)
		=> Create(JmesPathErrorType.LimitExceeded, message, null, innerException);

	/// <summary>
	/// Creates the error of an operand or argument of the wrong type.
	/// </summary>
	/// <param name="message">What is wrong.</param>
	/// <returns>The exception.</returns>
	public static JmesPathException InvalidType(string message)
		=> Create(JmesPathErrorType.InvalidType, message, null);

	/// <summary>
	/// Creates the error of a value outside what an operation accepts.
	/// </summary>
	/// <param name="message">What is wrong.</param>
	/// <param name="innerException">The exception that caused this one, if any.</param>
	/// <returns>The exception.</returns>
	public static JmesPathException InvalidValue(string message, Exception? innerException = null)
		=> Create(JmesPathErrorType.InvalidValue, message, null, innerException);

	/// <summary>
	/// Creates the error of reading a variable that is not bound.
	/// </summary>
	/// <param name="name">The name without the dollar sign.</param>
	/// <returns>The exception.</returns>
	public static JmesPathException UndefinedVariable(string name)
		=> Create(JmesPathErrorType.UndefinedVariable, $"There is no variable '${name}'.", null);

	/// <summary>
	/// Creates the error of an arithmetic result that is not a number.
	/// </summary>
	/// <param name="message">What is wrong.</param>
	/// <returns>The exception.</returns>
	public static JmesPathException NotANumber(string message)
		=> Create(JmesPathErrorType.NotANumber, message, null);

	private static string At(string message, int position)
		=> string.Create(CultureInfo.InvariantCulture, $"{message} (position {position})");

	private static JmesPathException Create(JmesPathErrorType errorType, string message, int? position, Exception? innerException = null)
		=> innerException is null
			? new(message) { ErrorType = errorType, Position = position }
			: new(message, innerException) { ErrorType = errorType, Position = position };
}
