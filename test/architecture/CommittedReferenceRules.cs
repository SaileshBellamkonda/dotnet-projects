// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;

namespace GoldBull.Architecture;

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
/// cannot keep naming a page that moved. It reads a path that starts a token; a path below another folder is left alone. It
/// also resolves the published-site address of a guide page (<c>.../page.html</c>) against <c>docs/guide/page.md</c>.
/// The exemption table is explicit, each row carries a reason, and a row that matches no tracked file is stale and
/// reported by <see cref="FindStaleExemptions"/>.
/// </para>
/// <para>
/// Commit messages cannot be scanned from the tree; a local commit hook and the written rule guard them.
/// </para>
/// </remarks>
internal static partial class CommittedReferenceRules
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
	private const string DANGLING_SITE_PAGE_REASON = "published-site address of a guide page that is not a tracked file";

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
		"""docs/(?<=(?:^|[^A-Za-z0-9_./\-])docs/)(?:[A-Za-z0-9_.\-]+/)*[A-Za-z0-9_.\-]+\.md(?![A-Za-z0-9_])""");

	private static readonly Regex _publishedPage = Compile(
		"""https://saileshbellamkonda\.github\.io/dotnet-projects/(?<page>(?:[A-Za-z0-9_.\-]+/)*[A-Za-z0-9_.\-]+)\.html(?![A-Za-z0-9_])""");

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
		new("src/berth/Modules/FirebirdSql/FirebirdSqlBuilder.cs", [CommittedReferenceRule.OutOfRepoPath], "It names a file path inside the container."),
		new("src/berth/Modules/FirebirdSql/FirebirdSqlBuilder.Generated.xml", [CommittedReferenceRule.OutOfRepoPath], "It names a file path inside the container."),
		new("src/berth/Modules/Db2/Db2Builder.Generated.xml", [CommittedReferenceRule.OutOfRepoPath], "It names a file path inside the container."),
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

	private sealed record TextPattern(CommittedReferenceRule Rule, Regex Pattern, string Reason);
}
