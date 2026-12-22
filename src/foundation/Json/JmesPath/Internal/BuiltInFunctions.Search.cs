// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// <c>index_of</c>, an extension of this engine.
/// </content>
internal static partial class BuiltInFunctions
{
	private static Value IndexOf(FunctionCall call)
		=> call.Value(0).Kind switch
		{
			ValueKind.String => IndexInText(call),
			ValueKind.Array => IndexInItems(call),
			_ => throw call.Wrong(0, "a string or an array"),
		};

	// The place counts code points. In well-formed text a match of code units always starts at one.
	private static Value IndexInText(FunctionCall call)
	{
		string subject = call.String(0);
		string search = call.String(1);
		call.Evaluator.Charge(TextSearch.Cost(subject.Length, search.Length));
		int found = TextSearch.IndexOf<char>(subject, search);
		return found < 0 ? Value.Null : Integer(CodePoints.Count(subject[..found]));
	}

	// The first item that == finds equal; each comparison is counted.
	private static Value IndexInItems(FunctionCall call)
	{
		Value[] items = call.Items(0);
		Value search = call.Value(1);
		for (int index = 0; index < items.Length; index++)
		{
			if (call.Evaluator.AreEqual(items[index], search))
			{
				return Integer(index);
			}
		}

		return Value.Null;
	}
}
