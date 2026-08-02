// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Specifies why a JMESPath expression could not be parsed or evaluated.
/// </summary>
public enum JmesPathErrorType
{
	/// <summary>The expression is not well formed.</summary>
	Syntax = 0,

	/// <summary>A function argument has the wrong type.</summary>
	InvalidType = 1,

	/// <summary>A function is called with the wrong number of arguments.</summary>
	InvalidArity = 2,

	/// <summary>The expression calls a function the engine does not have.</summary>
	UnknownFunction = 3,

	/// <summary>A value is outside what the operation accepts.</summary>
	InvalidValue = 4,

	/// <summary>The expression reads a variable that no enclosing <c>let</c> binds.</summary>
	UndefinedVariable = 5,

	/// <summary>An arithmetic result is not a number, for example after a division by zero or an overflow.</summary>
	NotANumber = 6,

	/// <summary>The expression, the document or the evaluation exceeds a limit.</summary>
	LimitExceeded = 7,
}
