// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The extension operators that raise and handle failures: <c>try</c> and <c>throw</c>.
/// </summary>
/// <remarks>
/// <para>
/// A failure of a limit of the engine is never handled.
/// </para>
/// </remarks>
internal static class ExtensionControlOperators
{
	// The arms run in order and the first that does not fail gives the result. The last of several reads {"type": ...} of the
	// failure before it as its data, and what it throws is not handled here.
	public static LogicValue Try(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		int last = arguments.Length - 1;
		JsonLogicException? failure = null;
		for (int index = 0; index < last; index++)
		{
			try
			{
				return arguments[index].Evaluate(evaluation);
			}
			catch (JsonLogicException exception) when (!exception.IsLimit)
			{
				failure = exception;
			}
		}

		// The last arm runs outside the handler, so it does not add to a stack that is being unwound.
		return failure is null ? arguments[last].Evaluate(evaluation) : Recover(arguments[last], failure, evaluation);
	}

	public static LogicValue Throw(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue thrown = arguments[0].Evaluate(evaluation);
		throw thrown.Kind switch
		{
			LogicKind.String => new JsonLogicException(TextTransforms.EnsureLength(thrown.Text)) { Thrown = thrown },
			LogicKind.Object => new JsonLogicException("The rule threw an object.") { Thrown = thrown },
			_ => new JsonLogicException("The operator \"throw\" takes a text or an object."),
		};
	}

	private static LogicValue Recover(LogicNode arm, JsonLogicException failure, LogicEvaluation evaluation)
	{
		OrderedDictionary<string, LogicValue> error = new(StringComparer.Ordinal)
		{
			["type"] = failure.Thrown ?? LogicValue.From(failure.Message),
		};

		LogicValue outer = evaluation.Data;
		evaluation.Data = LogicValue.From(error);
		try
		{
			return arm.Evaluate(evaluation);
		}
		finally
		{
			evaluation.Data = outer;
		}
	}
}
