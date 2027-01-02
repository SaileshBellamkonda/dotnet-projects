// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.Container.Internal;

/// <summary>Takes the secrets of an image out of the text the engine gave back.</summary>
internal sealed class ContainerRedaction
{
	private readonly SecretScrubber _scrubber;

	public ContainerRedaction(IEnumerable<string> secrets) => _scrubber = new SecretScrubber(secrets);

	/// <summary>Gets the length in bytes of the longest text that is taken out.</summary>
	public int LongestBytes => _scrubber.LongestByteCount;

	public string Apply(string text) => _scrubber.Apply(text);

	/// <summary>Redacts both streams and joins them, the standard output first, each cut from its start to its share of a length.</summary>
	/// <remarks>Each stream is redacted by itself: a chunk of one must never split a secret of the other.</remarks>
	public (string Text, bool Cut) ApplyAndCut(ContainerLogs logs, int maxLength)
	{
		(string output, bool outputCut) = ApplyAndCut(Encoding.UTF8.GetString(logs.Output.Tail), logs.Output.Cut, maxLength);
		(string error, bool errorCut) = ApplyAndCut(Encoding.UTF8.GetString(logs.Error.Tail), logs.Error.Cut, maxLength);
		// Each stream has half, and what one does not use goes to the other
		(string keptError, bool errorTrimmed) = Keep(error, maxLength - Math.Min(output.Length, maxLength / 2));
		(string keptOutput, bool outputTrimmed) = Keep(output, maxLength - keptError.Length);
		return (keptOutput + keptError, outputCut || errorCut || outputTrimmed || errorTrimmed);
	}

	/// <summary>Redacts the end of a text and cuts it to a length.</summary>
	/// <param name="text">The text.</param>
	/// <param name="headMissing">Whether the start is missing, so that the text can begin with the rest of a secret.</param>
	/// <param name="maxLength">The cap.</param>
	/// <returns>The text and whether something is left out.</returns>
	public (string Text, bool Cut) ApplyAndCut(string text, bool headMissing, int maxLength)
	{
		text = Apply(text);
		if (headMissing)
		{
			// The rest of a secret whose start was dropped matches nothing and is shorter than the longest one
			text = text[Math.Min(_scrubber.LongestLength, text.Length)..];
		}

		(string kept, bool cut) = Keep(text, maxLength);
		return (kept, cut || headMissing);
	}

	private static (string Text, bool Cut) Keep(string text, int maxLength)
	{
		if (text.Length <= maxLength)
		{
			return (text, false);
		}

		int start = text.Length - maxLength;
		return (text[(start < text.Length && char.IsLowSurrogate(text[start]) ? start + 1 : start)..], true);
	}
}
