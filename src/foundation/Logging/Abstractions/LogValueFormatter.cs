// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// Formatting helpers called by code the <c>LocalizedLoggerMessage</c> generator emits; not meant for direct use.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required by the repository's constant naming convention.")]
public static class LogValueFormatter
{
	/// <summary>
	/// The text written for a <see langword="null"/> value or collection.
	/// </summary>
	public const string NULL_TEXT = "(null)";

	/// <summary>
	/// Appends a collection as <c>[a, b, c]</c>, writing <c>(null)</c> for a <see langword="null"/> collection or item.
	/// </summary>
	/// <param name="handler">The handler that renders the message; its format provider formats each item.</param>
	/// <param name="values">The collection to render.</param>
	/// <remarks>
	/// Matches the text the framework's <c>[LoggerMessage]</c> generator produces for collections, except that items are
	/// formatted with the handler's culture instead of the invariant culture.
	/// </remarks>
	public static void AppendEnumerable(ref DefaultInterpolatedStringHandler handler, System.Collections.IEnumerable? values)
	{
		if (values is null)
		{
			handler.AppendLiteral(NULL_TEXT);
			return;
		}

		handler.AppendLiteral("[");
		bool first = true;

		foreach (object? item in values)
		{
			if (!first)
			{
				handler.AppendLiteral(", ");
			}

			first = false;

			if (item is null)
			{
				handler.AppendLiteral(NULL_TEXT);
			}
			else
			{
				handler.AppendFormatted(item);
			}
		}

		handler.AppendLiteral("]");
	}
}
