// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;

namespace GoldBull.Architecture;

internal static partial class CommittedReferenceRules
{
	/// <summary>
	/// Lists the anchors a Markdown page offers: one slug for each <c>#</c> heading outside code fences, with <c>-1</c>,
	/// <c>-2</c> and so on for repeats, and the ids of its <c>&lt;a id&gt;</c> and <c>&lt;a name&gt;</c> elements.
	/// </summary>
	/// <param name="markdown">The page text.</param>
	/// <returns>The anchors, without the leading <c>#</c>.</returns>
	public static IReadOnlySet<string> AnchorsOf(string markdown)
	{
		ArgumentNullException.ThrowIfNull(markdown);

		HashSet<string> anchors = new(StringComparer.Ordinal);
		Dictionary<string, int> repeats = new(StringComparer.Ordinal);

		foreach ((int _, string line) in LinesOutsideFences(markdown))
		{
			foreach (Match element in _htmlAnchor.Matches(_codeSpan.Replace(line, string.Empty)))
			{
				anchors.Add(element.Groups["id"].Value);
			}

			Match heading = _heading.Match(line);

			if (!heading.Success)
			{
				continue;
			}

			string slug = SlugOf(heading.Groups["text"].Value);
			string unique = slug;

			while (repeats.ContainsKey(unique))
			{
				repeats[slug]++;
				unique = string.Create(CultureInfo.InvariantCulture, $"{slug}-{repeats[slug]}");
			}

			repeats[unique] = 0;
			anchors.Add(unique);
		}

		return anchors;
	}

	private static string SlugOf(string heading)
	{
		List<string> code = [];
		string text = _headingCodeSpan.Replace(heading, match =>
		{
			code.Add(match.Groups["code"].Value.Trim());

			return string.Create(CultureInfo.InvariantCulture, $"\0{code.Count - 1}\0");
		});

		text = _headingLink.Replace(text, "${label}");
		text = _htmlTag.Replace(text, string.Empty);
		text = _underscoreEmphasis.Replace(text, "${body}");
		text = WebUtility.HtmlDecode(text);
		text = _protectedSpan.Replace(text, match => code[int.Parse(match.Groups["index"].Value, CultureInfo.InvariantCulture)]);

		StringBuilder slug = new(text.Length);

		foreach (Rune rune in text.EnumerateRunes())
		{
			if (rune.Value == ' ')
			{
				slug.Append('-');
			}
			else if (rune.Value == '-' || IsSlugCharacter(Rune.GetUnicodeCategory(rune)))
			{
				slug.Append(Rune.ToLowerInvariant(rune).ToString());
			}
		}

		return slug.ToString();
	}

	private static bool IsSlugCharacter(UnicodeCategory category) => category is
		UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or
		UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.NonSpacingMark or
		UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.DecimalDigitNumber or
		UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber or UnicodeCategory.ConnectorPunctuation;

	private static string? ReadIfPresent(string repositoryRoot, string path)
	{
		string fullPath = Path.Combine(repositoryRoot, path.Replace('/', Path.DirectorySeparatorChar));

		return File.Exists(fullPath) ? File.ReadAllText(fullPath, Encoding.UTF8) : null;
	}

	private static IEnumerable<(int Number, string Line)> LinesOutsideFences(string text)
	{
		string openingFence = string.Empty;
		int lineNumber = 0;

		foreach (string line in text.Split('\n'))
		{
			lineNumber++;
			Match fence = _fence.Match(line);

			if (openingFence.Length > 0)
			{
				if (fence.Success && IsClosingFence(openingFence, fence))
				{
					openingFence = string.Empty;
				}

				continue;
			}

			if (fence.Success)
			{
				openingFence = fence.Groups["marker"].Value;
				continue;
			}

			yield return (lineNumber, line);
		}
	}

	private static IEnumerable<CommittedReferenceViolation> ScanLinks(string relativePath, string text, TrackedPaths trackedPaths)
	{
		string directory = DirectoryOf(relativePath);
		Lazy<IReadOnlySet<string>> ownAnchors = new(() => AnchorsOf(text));

		foreach ((int lineNumber, string line) in LinesOutsideFences(text))
		{
			foreach (string target in LinkTargets(_codeSpan.Replace(line, string.Empty)))
			{
				CommittedReferenceViolation? violation = CheckLink(relativePath, directory, lineNumber, target, trackedPaths, ownAnchors);

				if (violation is not null)
				{
					yield return violation;
				}
			}
		}
	}

	private static IEnumerable<CommittedReferenceViolation> ScanDocumentationPaths(string relativePath, string text, TrackedPaths trackedPaths)
	{
		IEnumerable<CommittedReferenceViolation> paths = _documentationPath.Matches(text)
			.Where(match => !trackedPaths.Contains(match.Value))
			.Select(match => new CommittedReferenceViolation(relativePath, LineOf(text, match.Index), CommittedReferenceRule.DanglingDocPath, match.Value, DANGLING_DOC_PATH_REASON));

		IEnumerable<CommittedReferenceViolation> sitePages = _publishedPage.Matches(text)
			.Where(match => !trackedPaths.Contains($"docs/guide/{match.Groups["page"].Value}.md"))
			.Select(match => new CommittedReferenceViolation(relativePath, LineOf(text, match.Index), CommittedReferenceRule.DanglingDocPath, match.Value, DANGLING_SITE_PAGE_REASON));

		return paths.Concat(sitePages);
	}

	private static bool IsClosingFence(string openingFence, Match fence)
	{
		string marker = fence.Groups["marker"].Value;

		return marker[0] == openingFence[0]
			&& marker.Length >= openingFence.Length
			&& string.IsNullOrWhiteSpace(fence.Groups["rest"].Value);
	}

	private static IEnumerable<string> LinkTargets(string line)
	{
		foreach (Match match in _inlineLink.Matches(line))
		{
			yield return TargetOf(match);
		}

		Match definition = _referenceDefinition.Match(line);

		if (definition.Success)
		{
			yield return TargetOf(definition);
		}
	}

	private static string TargetOf(Match match) =>
		match.Groups["angle"].Success ? match.Groups["angle"].Value : match.Groups["bare"].Value;

	private static CommittedReferenceViolation? CheckLink(
		string relativePath, string directory, int line, string target, TrackedPaths trackedPaths, Lazy<IReadOnlySet<string>> ownAnchors)
	{
		if (target.Length == 0 || _externalTarget.IsMatch(target))
		{
			return null;
		}

		if (target[0] == '#')
		{
			string ownAnchor = Uri.UnescapeDataString(target[1..]);

			return ownAnchor.Length == 0 || ownAnchors.Value.Contains(ownAnchor)
				? null
				: new(relativePath, line, CommittedReferenceRule.BrokenMarkdownLink, target, MISSING_ANCHOR_REASON);
		}

		int suffix = target.IndexOfAny(['#', '?']);
		string path = Uri.UnescapeDataString(suffix < 0 ? target : target[..suffix]);

		if (path.Length == 0)
		{
			return null;
		}

		string? resolved = Resolve(directory, path);

		if (resolved is null)
		{
			return new(relativePath, line, CommittedReferenceRule.BrokenMarkdownLink, target, ESCAPING_LINK_REASON);
		}

		if (!trackedPaths.Contains(resolved))
		{
			return new(relativePath, line, CommittedReferenceRule.BrokenMarkdownLink, target, UNRESOLVED_LINK_REASON);
		}

		// A query such as ?plain=1 shows the source, where an anchor means a line number, not a heading.
		bool headingAnchor = suffix >= 0 && target[suffix] == '#' && target.Length > suffix + 1
			&& resolved.EndsWith(".md", StringComparison.OrdinalIgnoreCase);

		return headingAnchor && trackedPaths.AnchorsOf(resolved) is { } anchors && !anchors.Contains(Uri.UnescapeDataString(target[(suffix + 1)..]))
			? new(relativePath, line, CommittedReferenceRule.BrokenMarkdownLink, target, MISSING_ANCHOR_REASON)
			: null;
	}

	private static string? Resolve(string directory, string path)
	{
		List<string> segments = path[0] == '/' ? [] : [.. directory.Split('/', StringSplitOptions.RemoveEmptyEntries)];

		foreach (string segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
		{
			if (segment == ".")
			{
				continue;
			}

			if (segment == "..")
			{
				if (segments.Count == 0)
				{
					return null;
				}

				segments.RemoveAt(segments.Count - 1);
			}
			else
			{
				segments.Add(segment);
			}
		}

		return string.Join('/', segments);
	}

	private static string DirectoryOf(string relativePath)
	{
		int slash = relativePath.LastIndexOf('/');

		return slash < 0 ? string.Empty : relativePath[..slash];
	}
}
