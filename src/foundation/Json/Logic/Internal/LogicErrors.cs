// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// Turns the failures of parsing and evaluation into <see cref="JsonLogicException"/>.
/// </summary>
internal static class LogicErrors
{
	/// <summary>
	/// Determines whether an exception of another type means that a rule or its data cannot be used.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <returns><see langword="true"/> when the exception is to be wrapped.</returns>
	public static bool IsForeign(Exception exception)
		=> exception is ArgumentException or InvalidOperationException or FormatException or OverflowException
			or JsonException or InsufficientExecutionStackException;

	/// <summary>
	/// Creates the exception for a limit of the engine that was reached.
	/// </summary>
	/// <param name="message">Which limit was reached.</param>
	/// <returns>The exception, which <c>try</c> does not handle.</returns>
	public static JsonLogicException Limit(string message)
		=> new(message) { IsLimit = true };

	// Running out of stack, memory or regular expression time is a limit too, also when a custom operator or the log delegate throws it.
	public static JsonLogicException Wrap(Exception exception, string? name = null, string? path = null)
		=> new($"The rule could not be processed. {exception.Message}", exception)
		{
			Operator = name,
			Path = path,
			IsLimit = exception is InsufficientExecutionStackException or OutOfMemoryException or RegexMatchTimeoutException,
		};

	/// <summary>
	/// Adds the operation that failed to an exception that does not name its place yet.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <param name="name">The operator name.</param>
	/// <param name="path">The JSON Pointer of the operation.</param>
	/// <returns>A copy with the same message, cause, thrown value and limit mark.</returns>
	public static JsonLogicException Locate(JsonLogicException exception, string name, string path)
		=> exception.InnerException is { } cause
			? new(exception.Message, cause) { Operator = name, Path = path, Thrown = exception.Thrown, IsLimit = exception.IsLimit }
			: new(exception.Message) { Operator = name, Path = path, Thrown = exception.Thrown, IsLimit = exception.IsLimit };
}
