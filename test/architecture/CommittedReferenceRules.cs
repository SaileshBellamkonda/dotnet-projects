// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;

namespace GoldBull.Architecture;

/// <summary>
/// One rule of the committed-content boundary that <see cref="CommittedReferenceRules"/> enforces.
/// </summary>
internal enum CommittedReferenceRule
{
	/// <summary>
	/// Rule 1: the text names a git-ignored local path (local plans, local memory, worktrees, test results, status notes).
	/// </summary>
	IgnoredLocalPath = 1,

	/// <summary>
	/// Rule 2: the text names a path outside the repository (an absolute or home-directory path, or a sibling clone).
	/// </summary>
	OutOfRepoPath = 2,

	/// <summary>
	/// Rule 3: the text names a path of the pre-product-first layout, which no longer exists.
	/// </summary>
	DanglingLayoutPath = 3,

	/// <summary>
	/// Rule 4: the text cites an identifier of a local plan (decision, ledger, mandate, milestone, work-package, phase,
	/// task, plan-folder, group-key or group-folder id).
	/// </summary>
	PlanIdentifier = 4,

	/// <summary>
	/// Rule 5: a relative Markdown link whose target is neither a tracked file nor a directory holding tracked files, or
	/// whose <c>#anchor</c> names no heading of the target page.
	/// </summary>
	BrokenMarkdownLink = 5,

	/// <summary>
	/// Rule 6: the text names a documentation page (a <c>docs/</c> path ending in <c>.md</c>, an own-repository URL of one
	/// included) that is not a tracked file.
	/// </summary>
	DanglingDocPath = 6,
}

/// <summary>
/// One finding of <see cref="CommittedReferenceRules"/>.
/// </summary>
/// <param name="FilePath">The tracked file the finding is in, relative to the repository root with forward slashes.</param>
/// <param name="Line">The 1-based line of the finding.</param>
/// <param name="Rule">The rule that fired.</param>
/// <param name="Match">The matched text (for a Markdown link, the link target as written).</param>
/// <param name="Reason">A one-line explanation of why the match is out of bounds.</param>
internal sealed record CommittedReferenceViolation(string FilePath, int Line, CommittedReferenceRule Rule, string Match, string Reason)
{
	/// <summary>
	/// Renders the finding as one line for an assertion message.
	/// </summary>
	/// <returns>The file, line, rule, matched text and reason.</returns>
	public string Format() => $"{FilePath}:{Line}: {Rule} '{Match}' - {Reason}";
}

/// <summary>
/// A path glob that is allowed to contain text one or more rules would otherwise flag.
/// </summary>
/// <param name="PathGlob">The glob over repository-relative paths: <c>*</c> stays within a folder, <c>**</c> crosses folders, <c>?</c> is one character.</param>
/// <param name="Rules">The rules the matching files are exempt from.</param>
/// <param name="Reason">One short sentence saying why the exemption is legitimate.</param>
internal sealed record CommittedReferenceExemption(string PathGlob, ImmutableArray<CommittedReferenceRule> Rules, string Reason);

/// <summary>
/// The set of tracked files and of the directories that hold them, for resolving Markdown link targets and their anchors.
/// </summary>
internal sealed class TrackedPaths
{
	private readonly HashSet<string> _files;
	private readonly HashSet<string> _directories;
	private readonly Func<string, string?>? _readText;
	private readonly ConcurrentDictionary<string, IReadOnlySet<string>?> _anchors = new(StringComparer.Ordinal);

	/// <summary>
	/// Initializes a new instance of the <see cref="TrackedPaths"/> class.
	/// </summary>
	/// <param name="files">The tracked file paths, relative to the repository root with forward slashes.</param>
	/// <param name="readText">
	/// Returns the text of a tracked file, or <see langword="null"/> when it cannot be read. When omitted, the anchors of
	/// links into other files are not checked.
	/// </param>
	public TrackedPaths(IEnumerable<string> files, Func<string, string?>? readText = null)
	{
		ArgumentNullException.ThrowIfNull(files);

		_readText = readText;
		_files = new(files, StringComparer.Ordinal);
		_directories = new(StringComparer.Ordinal) { string.Empty };

		foreach (string file in _files)
		{
			for (int slash = file.IndexOf('/', StringComparison.Ordinal); slash >= 0; slash = file.IndexOf('/', slash + 1))
			{
				_directories.Add(file[..slash]);
			}
		}
	}

	/// <summary>
	/// Gets an instance that tracks nothing, so every relative link target is unresolvable.
	/// </summary>
	public static TrackedPaths Empty { get; } = new([]);

	/// <summary>
	/// Gets every tracked file path.
	/// </summary>
	public IReadOnlyCollection<string> Files => _files;

	/// <summary>
	/// Determines whether a path is a tracked file or a directory that holds at least one tracked file. The directory test
	/// is on whole path segments, so <c>docs/guid</c> is not a directory merely because <c>docs/guide.md</c> is a file.
	/// </summary>
	/// <param name="path">The normalized path, relative to the repository root; the empty string is the root.</param>
	/// <returns><see langword="true"/> when the path is a tracked file or a directory of tracked files.</returns>
	public bool Contains(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		return _files.Contains(path) || _directories.Contains(path);
	}

	/// <summary>
	/// Gets the anchors a tracked Markdown file offers, reading each file once.
	/// </summary>
	/// <param name="path">The normalized path of a tracked file, relative to the repository root.</param>
	/// <returns>The anchors, or <see langword="null"/> when the file's text is not available.</returns>
	public IReadOnlySet<string>? AnchorsOf(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		return _anchors.GetOrAdd(path, file => _readText?.Invoke(file) is { } text ? CommittedReferenceRules.AnchorsOf(text) : null);
	}
}

/// <summary>
/// What <see cref="CommittedReferenceRules.GetTrackedFiles"/> learned from git.
/// </summary>
/// <param name="Paths">Every tracked path, binary files and symbolic links included, for link and exemption checks.</param>
/// <param name="Scannable">The tracked text files small enough to scan, in the order git lists them.</param>
internal sealed record TrackedFiles(TrackedPaths Paths, ImmutableArray<string> Scannable);

/// <summary>
/// The rules and file readers behind <see cref="CommittedReferenceRuleTests"/>: committed files must not link to, cite or
/// depend on git-ignored or out-of-repo content, must not carry identifiers from local plans, and their relative Markdown
/// links (anchors included) and documentation paths must resolve.
/// </summary>
/// <remarks>
/// <para>
/// The scan reads the file list from <c>git ls-files</c> and never walks the disk. A disk walk would see local ignored
/// files and the nested worktrees under a hidden tool folder, which neither belong to the committed tree nor should
/// be able to hide a violation in it.
/// </para>
/// <para>
/// <see cref="Scan"/> is pure: it takes a path and the file's text, so probes run without touching the file system. Rules
/// 1 to 4 are text patterns, anchored on a keyword wherever the bare token is also an ordinary device or protocol token
/// (<c>R1</c>, <c>L2</c>, <c>VLAN 10</c>, <c>M5</c> alone). A bare group id (<c>G</c> and two digits) is likewise left out,
/// because it is also a numeric format specifier; only the dotted group key and the group-folder form are flagged. Rule 5
/// resolves the path part of every relative link in a Markdown file against the tracked paths, and an <c>#anchor</c> into a
/// Markdown page (or the linking page itself) against that page's heading slugs, formed as GitHub forms them, and its
/// <c>&lt;a id&gt;</c> elements. Anchors into other file types and external URLs are not checked, and only <c>#</c>
/// headings are read (not underlined ones).
/// Rule 6 resolves every <c>docs/</c> page path in any text file against the same tracked paths, so a comment or message
/// cannot keep naming a page that moved. It reads a path that starts a token or follows this repository's own
/// <c>blob/main</c> or <c>tree/main</c> URL; a path below another folder or on another host is left alone.
/// The exemption table is explicit, each row carries a reason, and a row that matches no tracked file is stale and
/// reported by <see cref="FindStaleExemptions"/>.
/// </para>
/// <para>
/// Commit messages cannot be scanned from the tree; a local commit hook and the written rule guard them.
/// </para>
/// </remarks>
internal static class CommittedReferenceRules
{
	private const int REGEX_TIMEOUT_SECONDS = 1;
	private const int GIT_TIMEOUT_SECONDS = 120;
	private const long MAX_SCANNED_FILE_BYTES = 2L * 1024 * 1024;

	private const string IGNORED_LOCAL_PATH_REASON = "git-ignored local path: a committed file must not cite it";
	private const string OUT_OF_REPO_PATH_REASON = "path outside the repository: a committed file must not depend on it";
	private const string DANGLING_LAYOUT_PATH_REASON = "path of the pre-product-first layout, which no longer exists";
	private const string PLAN_IDENTIFIER_REASON = "identifier of a local plan: restate the idea in prose instead";
	private const string UNRESOLVED_LINK_REASON = "relative link target is neither a tracked file nor a directory holding one";
	private const string ESCAPING_LINK_REASON = "relative link target leaves the repository";
	private const string MISSING_ANCHOR_REASON = "link anchor names no heading of the target page";
	private const string DANGLING_DOC_PATH_REASON = "documentation path that names no tracked file";

	private const string ALL_RULES_EXEMPT_OWN_SOURCES_REASON = "The scan's own sources contain the patterns they detect.";
	private const string DOCUMENTS_THE_RULE_REASON = "Documents the boundary rule, so it names the paths it forbids.";
	private const string CAPTURED_DEVICE_OUTPUT_REASON = "Captured device output is verbatim by design.";
	private const string VENDORED_DATA_REASON = "Vendored upstream data is verbatim by design.";
	private const string SYNTHETIC_DOC_PATHS_REASON = "Its probes use made-up documentation paths that are never read.";

	private static readonly Regex _inlineLink = Compile(
		"""\]\(\s*(?:<(?<angle>[^<>\r\n]*)>|(?<bare>(?:[^\s()]|\([^\s()]*\))*))""");

	private static readonly Regex _referenceDefinition = Compile(
		"""^ {0,3}\[[^\]\^\r\n][^\]\r\n]*\]:\s*(?:<(?<angle>[^<>\r\n]*)>|(?<bare>\S+))""");

	private static readonly Regex _codeSpan = Compile("""(`+)(?!`).*?(?<!`)\1(?!`)""");

	private static readonly Regex _fence = Compile("""^ {0,3}(?<marker>`{3,}|~{3,})(?<rest>[^\r\n]*)""");

	private static readonly Regex _heading = Compile(
		"""^ {0,3}(?:>[ \t]?)*#{1,6}(?:[ \t]+(?<text>.*?))?(?:[ \t]+#+)?[ \t]*\r?$""");

	private static readonly Regex _htmlAnchor = Compile("""<a\s[^<>]*?\b(?:id|name)=\x22(?<id>[^\x22]+)\x22""");

	private static readonly Regex _headingCodeSpan = Compile("""(?<ticks>`+)(?!`)(?<code>.*?)(?<!`)\k<ticks>(?!`)""");

	private static readonly Regex _headingLink = Compile("""!?\[(?<label>(?:[^\[\]]|\[[^\[\]]*\])*)\](?:\((?:[^()]|\([^()]*\))*\)|\[[^\]]*\])""");

	private static readonly Regex _htmlTag = Compile("""</?[A-Za-z][^<>]*>""");

	// Asterisks need no rule: the slug drops them. Underscores survive in a slug, so emphasis ones must go first.
	private static readonly Regex _underscoreEmphasis = Compile("""(?<![\p{L}\p{N}])(?<mark>_{1,2})(?=\S)(?<body>.+?)(?<=\S)\k<mark>(?![\p{L}\p{N}])""");

	private static readonly Regex _protectedSpan = Compile("\u0000(?<index>\\d+)\u0000");

	private static readonly Regex _externalTarget = Compile("""^(?:[A-Za-z][A-Za-z0-9+.\-]+:|//)""");

	// The lookbehind sits after the literal prefix, so the engine can search for "docs/" before it checks what precedes it.
	private static readonly Regex _documentationPath = Compile(
		"""docs/(?<=(?:^|[^A-Za-z0-9_./\-]|https://github\.com/SaileshBellamkonda/dotnet-projects/(?:blob|tree)/main/)docs/)(?:[A-Za-z0-9_.\-]+/)*[A-Za-z0-9_.\-]+\.md(?![A-Za-z0-9_])""");

	private static readonly ImmutableArray<TextPattern> _textPatterns =
	[
		.. Patterns(
			CommittedReferenceRule.IgnoredLocalPath,
			IGNORED_LOCAL_PATH_REASON,
			"""\.claude/(?:plans|memory|worktrees)\b""",
			"""\bSTATUS\.md\b""",
			"""\bTestResults/"""),
		.. Patterns(
			CommittedReferenceRule.OutOfRepoPath,
			OUT_OF_REPO_PATH_REASON,
			"""/home/[a-z_]""",
			"""/Users/[A-Za-z]""",
			"""[A-Za-z]:\\Users\\""",
			"""/tmp/claude""",
			"""\bdotnet-projects-v1\b"""),
		.. Patterns(
			CommittedReferenceRule.DanglingLayoutPath,
			DANGLING_LAYOUT_PATH_REASON,
			"""\b(?:src|test)/(?:core|dom|ifx)/""",
			"""\btest/integration/"""),
		.. Patterns(
			CommittedReferenceRule.PlanIdentifier,
			PLAN_IDENTIFIER_REASON,
			"""\b[Dd]ecision [ADMU]?\d+\b""",
			"""\b[Ll]edger L\d+\b""",
			"""\b[Mm]andate M\d+\b""",
			"""\b[Ww]ork package\b""",
			"""\bM\d+[a-z](?:-\d+[a-z]?)?\b""",
			"""\bPhase \d+[A-Z]\b""",
			"""\bT(?:[1-9]|1[0-7])\.(?:\d+|[A-Z]\d)\.\d+\b""",
			"""\b00(?:0[1-9]|1[0-7])-[a-z]""",
			"""\bplans/v\d+\b""",
			"""\bG\d{2}\.\d+""",
			"""\bG\d{2}-[a-z]"""),
	];

	private static readonly ConcurrentDictionary<string, Regex> _globs = new(StringComparer.Ordinal);

	private static readonly ImmutableArray<string> _repositoryRedirectingVariables = ["GIT_DIR", "GIT_INDEX_FILE", "GIT_WORK_TREE", "GIT_PREFIX"];

	/// <summary>
	/// Gets the explicit exemption table. Every row names a path glob, the rules it is exempt from and a one-sentence reason.
	/// A row whose glob matches no tracked file is stale; <see cref="FindStaleExemptions"/> reports it.
	/// </summary>
	public static ImmutableArray<CommittedReferenceExemption> Exemptions { get; } =
	[
		new(".gitignore", [.. Enum.GetValues<CommittedReferenceRule>()], "It exists to name the git-ignored paths."),
		new(".claude/settings.json", [CommittedReferenceRule.IgnoredLocalPath], "Tool configuration that points at local tooling."),
		new("CLAUDE.md", [CommittedReferenceRule.IgnoredLocalPath], DOCUMENTS_THE_RULE_REASON),
		new(
			"docs/dev/development-process.md",
			[CommittedReferenceRule.IgnoredLocalPath, CommittedReferenceRule.OutOfRepoPath, CommittedReferenceRule.DanglingLayoutPath],
			DOCUMENTS_THE_RULE_REASON),
		new("test/architecture/CommittedReferenceRule*.cs", [.. Enum.GetValues<CommittedReferenceRule>()], ALL_RULES_EXEMPT_OWN_SOURCES_REASON),
		new("test/architecture/ThirdPartyNoticeRuleTests.cs", [CommittedReferenceRule.DanglingDocPath], SYNTHETIC_DOC_PATHS_REASON),
		new(
			"test/nettiller/**/*Captures.cs",
			[CommittedReferenceRule.OutOfRepoPath, CommittedReferenceRule.DanglingLayoutPath, CommittedReferenceRule.PlanIdentifier],
			CAPTURED_DEVICE_OUTPUT_REASON),
		new(
			"test/nettiller/Templates/TextExtract/Fixtures/**",
			[CommittedReferenceRule.OutOfRepoPath, CommittedReferenceRule.DanglingLayoutPath, CommittedReferenceRule.PlanIdentifier],
			VENDORED_DATA_REASON),
		.. ExemptionsFor(ThirdPartyNoticeRules.VendoredTemplateFolders),
	];

	/// <summary>
	/// Derives the exemption rows of vendored data folders: one row for each folder, over everything below it.
	/// </summary>
	/// <param name="folders">The repository-relative folders of vendored data, without a trailing slash.</param>
	/// <returns>One row for each folder, in the order of the list, excusing the three rules that verbatim vendored data would break.</returns>
	public static ImmutableArray<CommittedReferenceExemption> ExemptionsFor(IEnumerable<string> folders)
	{
		ArgumentNullException.ThrowIfNull(folders);

		return
		[
			.. folders.Select(static folder => new CommittedReferenceExemption(
				folder + "/**",
				[CommittedReferenceRule.OutOfRepoPath, CommittedReferenceRule.DanglingLayoutPath, CommittedReferenceRule.PlanIdentifier],
				VENDORED_DATA_REASON)),
		];
	}

	/// <summary>
	/// Scans one file's text for every rule the exemption table does not excuse for that path.
	/// </summary>
	/// <param name="relativePath">The file path relative to the repository root, with forward slashes.</param>
	/// <param name="text">The file's text.</param>
	/// <param name="trackedPaths">
	/// The tracked paths that Markdown link targets and documentation paths resolve against. When omitted nothing is
	/// tracked, so every relative link in a Markdown file and every documentation path is reported; rules 1 to 4 do not use it.
	/// </param>
	/// <returns>The findings in line order; empty when the file is clean or fully exempt.</returns>
	public static IReadOnlyList<CommittedReferenceViolation> Scan(string relativePath, string text, TrackedPaths? trackedPaths = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
		ArgumentNullException.ThrowIfNull(text);

		ImmutableArray<CommittedReferenceRule> exempt = ExemptRulesFor(relativePath);
		List<CommittedReferenceViolation> violations = [];

		foreach (TextPattern pattern in _textPatterns.Where(pattern => !exempt.Contains(pattern.Rule)))
		{
			foreach (Match match in pattern.Pattern.Matches(text))
			{
				violations.Add(new(relativePath, LineOf(text, match.Index), pattern.Rule, match.Value, pattern.Reason));
			}
		}

		if (relativePath.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && !exempt.Contains(CommittedReferenceRule.BrokenMarkdownLink))
		{
			violations.AddRange(ScanLinks(relativePath, text, trackedPaths ?? TrackedPaths.Empty));
		}

		if (!exempt.Contains(CommittedReferenceRule.DanglingDocPath))
		{
			violations.AddRange(ScanDocumentationPaths(relativePath, text, trackedPaths ?? TrackedPaths.Empty));
		}

		return [.. violations.OrderBy(static violation => violation.Line)];
	}

	/// <summary>
	/// Determines whether a path matches a glob.
	/// </summary>
	/// <param name="glob">The glob: <c>*</c> stays within a folder, <c>**</c> crosses folders (and <c>**/</c> may match no folder), <c>?</c> is one character.</param>
	/// <param name="path">The repository-relative path, with forward slashes.</param>
	/// <returns><see langword="true"/> when the whole path matches.</returns>
	public static bool MatchesGlob(string glob, string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(glob);
		ArgumentNullException.ThrowIfNull(path);

		return _globs.GetOrAdd(glob, CompileGlob).IsMatch(path);
	}

	/// <summary>
	/// Finds the exemptions that match no tracked file. An exemption that outlives the files it excused would silently widen
	/// the rule for whatever is later added under that glob, so it counts as a violation itself.
	/// </summary>
	/// <param name="trackedPaths">The tracked paths.</param>
	/// <param name="exemptions">The exemptions to check; <see cref="Exemptions"/> when omitted.</param>
	/// <returns>One message per stale exemption; empty when every exemption matches a tracked file.</returns>
	public static List<string> FindStaleExemptions(TrackedPaths trackedPaths, IEnumerable<CommittedReferenceExemption>? exemptions = null)
	{
		ArgumentNullException.ThrowIfNull(trackedPaths);

		return
		[
			.. (exemptions ?? Exemptions)
				.Where(exemption => !trackedPaths.Files.Any(file => MatchesGlob(exemption.PathGlob, file)))
				.Select(static exemption => $"'{exemption.PathGlob}' matches no tracked file; remove the exemption ({exemption.Reason})")
		];
	}

	/// <summary>
	/// Lists the files git tracks and decides which of them can be scanned. Runs <c>git ls-files -z --eol</c> in the
	/// repository root, so only tracked files are ever considered.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <returns>
	/// Every tracked path, plus the subset worth scanning: files whose working-tree copy git classifies as text and that are
	/// at most 2 MiB. Binary files, symbolic links, files missing from the working tree and oversized files are not scanned.
	/// </returns>
	/// <remarks>
	/// The classification uses the working-tree side of the <c>--eol</c> output, because that describes the bytes that are
	/// read. The index side reports <c>none</c> both for an empty file and for an intent-to-add entry, which must be scanned.
	/// </remarks>
	/// <exception cref="InvalidOperationException">git exited with a non-zero code.</exception>
	/// <exception cref="TimeoutException">git did not finish in time and was killed.</exception>
	public static TrackedFiles GetTrackedFiles(string repositoryRoot)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

		string output = RunGit(repositoryRoot, "ls-files", "-z", "--eol");
		List<string> all = [];
		List<string> scannable = [];

		foreach (string entry in output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
		{
			int tab = entry.IndexOf('\t', StringComparison.Ordinal);
			if (tab < 0)
			{
				continue;
			}

			string path = entry[(tab + 1)..];
			all.Add(path);

			if (IsScannable(entry[..tab], Path.Combine(repositoryRoot, path.Replace('/', Path.DirectorySeparatorChar))))
			{
				scannable.Add(path);
			}
		}

		return new TrackedFiles(new TrackedPaths(all, path => ReadIfPresent(repositoryRoot, path)), [.. scannable]);
	}

	/// <summary>
	/// Scans every tracked text file in the repository.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <returns>The findings in file order, then line order; empty when the tree is clean.</returns>
	public static IReadOnlyList<CommittedReferenceViolation> FindViolations(string repositoryRoot)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

		TrackedFiles tracked = GetTrackedFiles(repositoryRoot);
		List<CommittedReferenceViolation> violations = [];

		foreach (string path in tracked.Scannable)
		{
			string text = File.ReadAllText(Path.Combine(repositoryRoot, path.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);
			violations.AddRange(Scan(path, text, tracked.Paths));
		}

		return violations;
	}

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

	private static IEnumerable<TextPattern> Patterns(CommittedReferenceRule rule, string reason, params string[] patterns) =>
		patterns.Select(pattern => new TextPattern(rule, Compile(pattern), reason));

	private static Regex Compile(string pattern) =>
		new(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(REGEX_TIMEOUT_SECONDS));

	private static Regex CompileGlob(string glob)
	{
		StringBuilder pattern = new("^");

		for (int index = 0; index < glob.Length; index++)
		{
			char current = glob[index];

			if (current == '*' && index + 1 < glob.Length && glob[index + 1] == '*')
			{
				index++;

				if (index + 1 < glob.Length && glob[index + 1] == '/')
				{
					index++;
					pattern.Append("(?:.*/)?");
				}
				else
				{
					pattern.Append(".*");
				}
			}
			else if (current == '*')
			{
				pattern.Append("[^/]*");
			}
			else if (current == '?')
			{
				pattern.Append("[^/]");
			}
			else
			{
				pattern.Append(Regex.Escape(current.ToString()));
			}
		}

		pattern.Append('$');
		return new Regex(pattern.ToString(), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(REGEX_TIMEOUT_SECONDS));
	}

	private static ImmutableArray<CommittedReferenceRule> ExemptRulesFor(string relativePath) =>
	[
		.. Exemptions
			.Where(exemption => MatchesGlob(exemption.PathGlob, relativePath))
			.SelectMany(static exemption => exemption.Rules)
			.Distinct()
	];

	private static int LineOf(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;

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

	private static IEnumerable<CommittedReferenceViolation> ScanDocumentationPaths(string relativePath, string text, TrackedPaths trackedPaths) =>
		_documentationPath.Matches(text)
			.Where(match => !trackedPaths.Contains(match.Value))
			.Select(match => new CommittedReferenceViolation(relativePath, LineOf(text, match.Index), CommittedReferenceRule.DanglingDocPath, match.Value, DANGLING_DOC_PATH_REASON));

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

	private static bool IsScannable(string classification, string fullPath)
	{
		string[] fields = classification.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		string index = FieldValue(fields, "i/");
		string workingTree = FieldValue(fields, "w/");

		if (workingTree.Length == 0 || index == "-text" || workingTree == "-text")
		{
			return false;
		}

		FileInfo file = new(fullPath);

		return file.Exists && file.LinkTarget is null && file.Length <= MAX_SCANNED_FILE_BYTES;
	}

	private static string FieldValue(string[] fields, string prefix) =>
		fields.FirstOrDefault(field => field.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..] ?? string.Empty;

	/// <summary>
	/// Runs <c>git</c> in a directory and returns its standard output. The wait is bounded: git is killed if it does not
	/// finish within two minutes.
	/// </summary>
	/// <param name="workingDirectory">The directory git runs in; it decides which repository is read.</param>
	/// <param name="arguments">The git arguments, passed as separate arguments and never through a shell.</param>
	/// <returns>The standard output, decoded as UTF-8.</returns>
	/// <remarks>
	/// The variables that redirect git to another repository (<c>GIT_DIR</c>, <c>GIT_INDEX_FILE</c>, <c>GIT_WORK_TREE</c>,
	/// <c>GIT_PREFIX</c>) are removed from the child environment, so a test run from inside a git hook still reads the
	/// repository that contains <paramref name="workingDirectory"/>.
	/// </remarks>
	/// <exception cref="InvalidOperationException">git exited with a non-zero code.</exception>
	/// <exception cref="TimeoutException">git did not finish in time and was killed.</exception>
	public static string RunGit(string workingDirectory, params string[] arguments)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
		ArgumentNullException.ThrowIfNull(arguments);

		ProcessStartInfo startInfo = new("git")
		{
			WorkingDirectory = workingDirectory,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8,
			UseShellExecute = false,
			CreateNoWindow = true,
		};

		foreach (string argument in arguments)
		{
			startInfo.ArgumentList.Add(argument);
		}

		foreach (string variable in _repositoryRedirectingVariables)
		{
			startInfo.Environment.Remove(variable);
		}

		StringBuilder errors = new();
		using Process process = new() { StartInfo = startInfo };
		process.ErrorDataReceived += (_, e) =>
		{
			if (e.Data is not null)
			{
				errors.AppendLine(e.Data);
			}
		};

		process.Start();
		process.BeginErrorReadLine();

		using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(GIT_TIMEOUT_SECONDS));
		using CancellationTokenRegistration killOnTimeout = timeout.Token.Register(static state => KillQuietly((Process)state!), process);

		// Standard output is drained to the end before waiting, so a listing larger than the pipe buffer cannot deadlock
		// git; the kill registration bounds the wait by closing the pipe if git never finishes.
		string output = process.StandardOutput.ReadToEnd();
		process.WaitForExit();

		if (timeout.IsCancellationRequested)
		{
			throw new TimeoutException($"git {string.Join(' ', arguments)} did not finish within {GIT_TIMEOUT_SECONDS} seconds.");
		}

		return process.ExitCode == 0
			? output
			: throw new InvalidOperationException($"git {string.Join(' ', arguments)} exited with code {process.ExitCode}: {errors}");
	}

	private static void KillQuietly(Process process)
	{
		try
		{
			process.Kill(entireProcessTree: true);
		}
		catch (InvalidOperationException)
		{
			// The process already exited.
		}
	}

	private sealed record TextPattern(CommittedReferenceRule Rule, Regex Pattern, string Reason);
}
