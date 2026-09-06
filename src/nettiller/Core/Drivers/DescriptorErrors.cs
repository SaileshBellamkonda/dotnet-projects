// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Turns the error patterns of a descriptor into the single expression the configuration engine matches.
/// </summary>
internal static class DescriptorErrors
{
	/// <summary>Combines the error patterns of one scope into one alternation.</summary>
	/// <param name="descriptor">The descriptor.</param>
	/// <param name="scope">The scope whose patterns are combined.</param>
	/// <returns>
	/// An expression in which each pattern keeps its own options through an inline option group, so patterns with different options can share one expression;
	/// the empty string when the descriptor has no pattern of the scope.
	/// </returns>
	internal static string Combine(PlatformDescriptor descriptor, ErrorScope scope)
	{
		ArgumentNullException.ThrowIfNull(descriptor);

		List<string> parts = [];
		foreach (ErrorPattern pattern in descriptor.ErrorPatterns)
		{
			if (pattern.Scope == scope)
			{
				parts.Add(Group(pattern));
			}
		}

		return string.Join('|', parts);
	}

	private static string Group(ErrorPattern pattern)
	{
		StringBuilder options = new(4);
		if ((pattern.Options & RegexOptions.IgnoreCase) != 0)
		{
			options.Append('i');
		}

		if ((pattern.Options & RegexOptions.Multiline) != 0)
		{
			options.Append('m');
		}

		if ((pattern.Options & RegexOptions.Singleline) != 0)
		{
			options.Append('s');
		}

		if ((pattern.Options & RegexOptions.IgnorePatternWhitespace) != 0)
		{
			options.Append('x');
		}

		if ((pattern.Options & RegexOptions.ExplicitCapture) != 0)
		{
			options.Append('n');
		}

		return $"(?{options}:{pattern.Pattern})";
	}
}
