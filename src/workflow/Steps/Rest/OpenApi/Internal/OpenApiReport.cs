// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Rest.Internal;

namespace GoldBull.Workflow.Steps.Rest.OpenApi.Internal;

/// <summary>Collects the warnings and authentication hints of an import, and counts the text the import reads.</summary>
/// <remarks>References make one text of a document be read many times, so each use counts, not each text.</remarks>
internal sealed class OpenApiReport
{
	private const int MAX_LINES = 500;
	private const int MAX_NAME = 100;
	private const int MAX_TEXT = 32 * 1024 * 1024;

	// What a use costs besides its characters, so that short texts cannot be used without end.
	private const int USE = 64;

	private readonly List<string> _warnings = [];
	private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
	private long _text;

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

	/// <summary>Counts one use of a text of the document, before it is searched, copied or compared.</summary>
	public void Charge(string text)
	{
		_text += text.Length + USE;
		if (_text > MAX_TEXT)
		{
			throw new OpenApiRefusedException("the texts of the document, counted at every use, pass 32 million characters.");
		}
	}

	/// <summary>A name from the document as a line may repeat it: short, on one line, and not when it looks like a secret.</summary>
	public string Name(string? name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return "(unnamed)";
		}

		Charge(name);
		if (RestSecretRules.HoldsSecret(name))
		{
			return "(hidden)";
		}

		string cut = name.Length <= MAX_NAME ? name : name[..MAX_NAME];
		return string.Concat(cut.Select(character => char.IsControl(character) || char.IsSurrogate(character) ? '?' : character));
	}

	/// <summary>A text of the document as a definition may keep it: cut to a length, and not when it looks like a secret.</summary>
	public string? Text(string? text, int longest)
	{
		if (text is null)
		{
			return null;
		}

		Charge(text);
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
