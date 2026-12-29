// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Rest.Internal;

namespace GoldBull.Workflow.Steps.Rest.OpenApi.Internal;

/// <summary>Collects the warnings and authentication hints of an import.</summary>
internal sealed class OpenApiReport
{
	private const int MAX_LINES = 500;
	private const int MAX_NAME = 100;

	private readonly List<string> _warnings = [];
	private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

	public IReadOnlyList<string> Warnings => _warnings;

	public List<string> Hints { get; } = [];

	/// <summary>Adds a warning once.</summary>
	public void Warn(string warning)
	{
		if (_warnings.Count < MAX_LINES && _seen.Add(warning))
		{
			_warnings.Add(warning);
		}
	}

	/// <summary>A name from the document as a line may repeat it: short, on one line, and not when it looks like a secret.</summary>
	public static string Name(string? name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return "(unnamed)";
		}

		if (RestSecretRules.HoldsSecret(name))
		{
			return "(hidden)";
		}

		string cut = name.Length <= MAX_NAME ? name : name[..MAX_NAME];
		return string.Concat(cut.Select(character => char.IsControl(character) || char.IsSurrogate(character) ? '?' : character));
	}

	/// <summary>A text of the document as a definition may keep it: cut to a length, and not when it looks like a secret.</summary>
	public static string? Text(string? text, int longest)
	{
		if (string.IsNullOrWhiteSpace(text) || RestSecretRules.HoldsSecret(text))
		{
			return null;
		}

		if (text.Length <= longest)
		{
			return text;
		}

		return text[..(char.IsHighSurrogate(text[longest - 1]) ? longest - 1 : longest)];
	}
}
