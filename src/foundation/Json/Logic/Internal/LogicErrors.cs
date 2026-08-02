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

	public static JsonLogicException Wrap(Exception exception, string? name = null, string? path = null)
		=> new($"The rule could not be processed. {exception.Message}", exception) { Operator = name, Path = path };

	/// <summary>
	/// Adds the operation that failed to an exception that does not name its place yet.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <param name="name">The operator name.</param>
	/// <param name="path">The JSON Pointer of the operation.</param>
	/// <returns>A copy with the same message and cause.</returns>
	public static JsonLogicException Locate(JsonLogicException exception, string name, string path)
		=> exception.InnerException is { } cause
			? new(exception.Message, cause) { Operator = name, Path = path }
			: new(exception.Message) { Operator = name, Path = path };
}
