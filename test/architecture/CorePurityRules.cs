// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The kind of a word in the purity vocabulary.
/// </summary>
internal enum PurityWordClass
{
	/// <summary>
	/// The name of a device vendor, an operating system or a platform family.
	/// </summary>
	Vendor = 0,

	/// <summary>
	/// The name of a wire or management protocol.
	/// </summary>
	Protocol = 1,
}

/// <summary>
/// Where a vocabulary word was found.
/// </summary>
internal enum PurityOrigin
{
	/// <summary>
	/// A declaration identifier.
	/// </summary>
	Declaration = 0,

	/// <summary>
	/// A string literal.
	/// </summary>
	Literal = 1,
}

/// <summary>
/// One word of the closed vocabulary.
/// </summary>
/// <param name="Word">The word in lower case, letters and digits only.</param>
/// <param name="Class">The kind of the word.</param>
/// <param name="Reason">Why the word names something that does not belong in the core.</param>
internal sealed record PurityWord(string Word, PurityWordClass Class, string Reason);

/// <summary>
/// A word that looks like vocabulary but is deliberately not part of it.
/// </summary>
/// <param name="Word">The word in lower case.</param>
/// <param name="Reason">Why the word stays in the core.</param>
internal sealed record ExcludedWord(string Word, string Reason);

/// <summary>
/// One occurrence of a vocabulary word in a declaration or a string literal.
/// </summary>
/// <param name="Line">The one-based line on which the identifier or literal starts.</param>
/// <param name="Word">The vocabulary word that matched, in lower case.</param>
/// <param name="Class">The kind of the word.</param>
/// <param name="Origin">Whether the word is in a declaration or in a literal.</param>
internal readonly record struct PurityHit(int Line, string Word, PurityWordClass Class, PurityOrigin Origin);

/// <summary>
/// One entry of the allow-list: a file that still holds vocabulary words, and how many.
/// </summary>
/// <param name="Path">The repository-relative path of the file.</param>
/// <param name="MaxHits">The number of hits the file may hold; more fails, fewer fails too, so the entry only shrinks.</param>
/// <param name="Remover">A neutral label for what removes the hits: a target project or a short description.</param>
/// <param name="Reason">Why the hits are tolerated for now.</param>
internal sealed record PurityAllowance(string Path, int MaxHits, string Remover, string Reason);

/// <summary>
/// One entry of a budget (folders, packages or grants): a name the core may have today.
/// </summary>
/// <param name="Name">The folder, the package id or the assembly name.</param>
/// <param name="Remover">A neutral label for what removes the entry; <see langword="null"/> when it is part of the target shape.</param>
/// <param name="Reason">Why the entry is part of the core.</param>
internal sealed record PurityBudgetEntry(string Name, string? Remover, string Reason);

/// <summary>
/// The core purity rule: the device core (<c>src/nettiller/Core</c>) names no device vendor and no wire protocol. Vendors and
/// protocols are separate projects that plug into the core through its public extension surface.
/// </summary>
/// <remarks>
/// <para>
/// <b>Scan.</b> Every tracked C# file below <see cref="SCAN_ROOT"/> is parsed once. The checked text is the declaration
/// identifiers (namespace segments, types, members, enum members, parameters, type parameters, locals, pattern and query
/// variables, tuple element names, aliases) and the string-literal tokens (regular, verbatim, raw, interpolated text parts,
/// UTF-8). Comments, documentation comments and other trivia are not scanned, and neither are references: a name that is
/// only used is the business of the project that declares it. A declaration inside a preprocessor-disabled region is not
/// part of the parsed tree; the core has no such region.
/// </para>
/// <para>
/// <b>Matching.</b> A declaration identifier is split on letter-case humps, digits and underscores into one list of segments
/// (<c>NX_OS_NAME</c> and <c>NxOsName</c> give the same segments, see <see cref="FindIdentifierWords"/>). A string literal is
/// cut into runs of letters and digits at every other character, including spaces and underscores, and each run is split on
/// its own, so that prose such as <c>"as a result"</c> never forms a word across its spaces (see <see cref="FindWords"/>).
/// A vocabulary word matches when it equals one segment or the concatenation of consecutive segments, case-insensitively, and
/// never a part of one segment: <c>NetConfThing</c> yields <c>netconf</c>, <c>MikroTikDriver</c> yields <c>mikrotik</c>,
/// <c>PALO_ALTO_GROUP</c> yields <c>paloalto</c>, <c>FORTI_OS_NAME</c> yields <c>fortios</c> and not <c>forti</c>,
/// <c>"cisco_ios"</c> yields <c>cisco</c> and <c>ios</c>, <c>IsShellSafe</c> and <c>Biosphere</c> yield nothing. The longest
/// concatenation wins and each segment is used once, so the counts do not depend on the order of the vocabulary. A compound
/// that has neither a case hump nor a separator is out of reach by design: <c>SSHv2</c> and <c>SSHd</c> split before their
/// last capital, and a lower-case <c>iosxr</c> is a single segment.
/// </para>
/// <para>
/// <b>Allow-list.</b> <see cref="CorePurityAllowList.Entries"/> records, per file, the most hits it may hold. The list only
/// shrinks: a file above its entry fails, a file below it fails too (lower the entry, or remove it when the file is clean),
/// an entry for a file that is gone fails, and a file with hits and no entry fails. The change that removes a vendor or
/// protocol name from the core therefore lowers or deletes its entries in the same commit, and none is ever added or
/// raised. Findings name the file, the line and the check and give the vocabulary word; they never quote the literal. A file
/// lists its first <see cref="MAX_FINDINGS_PER_FILE"/> hits and one more finding that counts the rest.
/// </para>
/// <para>
/// <b>Budgets.</b> The folders of the core (top level and second level), its <c>PackageReference</c> items and its
/// <c>InternalsVisibleTo</c> grants (project items and assembly attributes) are compared with recorded sets under the same
/// shrink-only semantics: a new entry fails, an entry that no longer applies fails. New code that does not belong in the
/// core goes into its own project; the budget is not widened.
/// </para>
/// <para>
/// <b>Scope.</b> <see cref="FindEmptyScanRoot"/> fails when no C# file was scanned below the root, so a moved folder cannot
/// make the rule pass on an empty set. The files of this rule (and its tests) are outside the scanned folder, so they need no
/// exemption.
/// </para>
/// <para>
/// <b>Report mode.</b> <see cref="RenderReport"/> renders the allow-list entries that the current tree needs; the repository
/// test writes them to the file named by the <see cref="REPORT_VARIABLE"/> environment variable, so the list is regenerated
/// from the report and never counted by hand.
/// </para>
/// </remarks>
internal static partial class CorePurityRules
{
	/// <summary>
	/// The name that findings about the vocabulary start with; the check follows it.
	/// </summary>
	public const string RULE = "core-purity";

	/// <summary>
	/// The repository-relative folder that the rule scans.
	/// </summary>
	public const string SCAN_ROOT = "src/nettiller/Core";

	/// <summary>
	/// The repository-relative path of the project file of the scanned folder; the package and grant budgets read it.
	/// </summary>
	public const string PROJECT_FILE = "src/nettiller/Core/NetTiller.Core.csproj";

	/// <summary>
	/// The environment variable that switches the repository test to report mode: its value is the file the report is written to.
	/// </summary>
	public const string REPORT_VARIABLE = "CORE_PURITY_REPORT";

	/// <summary>
	/// The text that a generated report puts where a person has to write a remover label or a reason; the list check refuses it.
	/// </summary>
	public const string UNASSIGNED = "UNASSIGNED";

	/// <summary>
	/// The most findings reported for one file; the rest are counted in one more finding.
	/// </summary>
	private const int MAX_FINDINGS_PER_FILE = 8;

	/// <summary>
	/// The check name of the findings about vocabulary words in sources.
	/// </summary>
	private const string VOCABULARY_CHECK = RULE + " vocabulary";

	/// <summary>
	/// The check name of the findings about the allow-list and the vocabulary themselves.
	/// </summary>
	private const string LIST_CHECK = RULE + " allow-list";

	/// <summary>
	/// The check name of the findings about the scan root.
	/// </summary>
	private const string SCOPE_CHECK = RULE + " scope";

	/// <summary>
	/// The check name of the findings about the folders of the core.
	/// </summary>
	private const string FOLDERS_CHECK = RULE + " folders";

	/// <summary>
	/// The check name of the findings about the packages of the core.
	/// </summary>
	private const string PACKAGES_CHECK = RULE + " packages";

	/// <summary>
	/// The check name of the findings about the grants of the core.
	/// </summary>
	private const string GRANTS_CHECK = RULE + " grants";

	/// <summary>
	/// The closed vocabulary: vendor, operating-system and platform names, then protocol names. A word is added only with a
	/// reason, and only when the core has no business naming it.
	/// </summary>
	public static ImmutableArray<PurityWord> Vocabulary { get; } =
	[
		Vendor("cisco", "Cisco platform family: the IOS, NX-OS, ASA and IOS XR drivers, their command sets, data and templates belong to the Cisco driver project."),
		Vendor("ios", "Cisco IOS platform key and family name."),
		Vendor("xr", "Cisco IOS XR platform name."),
		Vendor("nxos", "Cisco NX-OS platform key and family name."),
		Vendor("asa", "Cisco ASA firewall platform key and family name."),
		Vendor("arista", "Arista platform family: the EOS driver and its data belong to the Arista driver project."),
		Vendor("eos", "Arista EOS platform key and family name."),
		Vendor("juniper", "Juniper platform family: the Junos driver and its data belong to the Juniper driver project."),
		Vendor("junos", "Juniper Junos platform key and family name."),
		Vendor("huawei", "Huawei platform family: the VRP drivers and their data belong to the Huawei driver project."),
		Vendor("vrp", "Huawei VRP platform name."),
		Vendor("vrpv8", "Huawei VRP version 8 platform key."),
		Vendor("paloalto", "Palo Alto platform family: the PAN-OS driver and its data belong to the Palo Alto driver project."),
		Vendor("panos", "Palo Alto PAN-OS platform key and family name."),
		Vendor("fortinet", "Fortinet platform family: the FortiOS driver and its data belong to the Fortinet driver project."),
		Vendor("forti", "Fortinet product-name stem (FortiOS, FortiGate): state and rules named after a Fortinet product belong to the Fortinet driver project."),
		Vendor("fortios", "Fortinet FortiOS platform key, family name and redaction rules."),
		Vendor("mikrotik", "MikroTik platform family: the RouterOS driver and its data belong to the MikroTik driver project."),
		Vendor("routeros", "MikroTik RouterOS platform key and family name."),
		Vendor("nokia", "Nokia platform family: the SR Linux driver and its data belong to the Nokia driver project."),
		Vendor("srl", "Nokia SR Linux platform key."),
		Vendor("linux", "Linux host platform: the Linux driver, its command set and templates belong to the Linux driver project."),
		Vendor("frr", "FRRouting platform: the FRR driver and its data belong to the FRR driver project."),
		Vendor("vyos", "VyOS platform: the VyOS driver, its data and redaction rules belong to the VyOS driver project."),
		Vendor("vyatta", "Vyatta platform name of the VyOS template family."),
		Protocol("ssh", "SSH wire protocol: the channel types and the library binding belong to the SSH protocol package."),
		Protocol("telnet", "Telnet wire protocol: the transport belongs to the Telnet protocol package; the core describes login by dialog, not by protocol."),
		Protocol("netconf", "NETCONF management protocol: a protocol capability is a protocol package, never a core name."),
		Protocol("restconf", "RESTCONF management protocol: a protocol capability is a protocol package, never a core name."),
		Protocol("gnmi", "gNMI management protocol: a protocol capability is a protocol package, never a core name."),
		Protocol("scp", "SCP file-transfer protocol: transfers are described by capability, not by protocol name."),
		Protocol("sftp", "SFTP file-transfer protocol: transfers are described by capability, not by protocol name."),
	];

	/// <summary>
	/// The words that look like vocabulary but are not: generic device-configuration vocabulary that the core keeps.
	/// </summary>
	public static ImmutableArray<ExcludedWord> ExcludedWords { get; } =
	[
		new("snmp", "Generic built-in redaction rule stays in the core: community strings are secrets on every platform."),
		new("tacacs", "Generic built-in redaction rule stays in the core: the shared key of an authentication server is a secret on every platform."),
		new("radius", "Generic built-in redaction rule stays in the core: the shared key of an authentication server is a secret on every platform."),
		new("bgp", "Generic routing configuration vocabulary: names a configuration section, not a vendor or a transport."),
	];

	private static readonly FrozenSet<string> _words = Vocabulary.Select(static word => word.Word).ToFrozenSet(StringComparer.OrdinalIgnoreCase);

	private static readonly FrozenDictionary<string, PurityWordClass> _classes = Vocabulary.ToFrozenDictionary(static word => word.Word, static word => word.Class, StringComparer.Ordinal);

	private static readonly int _longestWord = Vocabulary.Max(static word => word.Word.Length);

	/// <summary>
	/// Finds the vocabulary words in a text, run by run: the text is cut into runs of letters and digits and a word never spans
	/// two runs. This is the matching of string literals.
	/// </summary>
	/// <param name="text">The value of a string literal, or any other free text.</param>
	/// <returns>The matched words in lower case, in text order; one entry per occurrence, empty when the text is clean.</returns>
	public static IReadOnlyList<string> FindWords(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		List<string> words = [];

		foreach (ValueMatch run in WordRunRegex().EnumerateMatches(text))
		{
			words.AddRange(MatchSegments(SplitSegments(text.Substring(run.Index, run.Length))));
		}

		return words;
	}

	/// <summary>
	/// Finds the vocabulary words in a declaration identifier: the segments of all its underscore-separated runs form one list,
	/// so that <c>NX_OS_NAME</c> yields <c>nxos</c> exactly as <c>NxOsName</c> does.
	/// </summary>
	/// <param name="identifier">The value text of a declaration identifier.</param>
	/// <returns>The matched words in lower case, in identifier order; one entry per occurrence, empty when the identifier is clean.</returns>
	public static IReadOnlyList<string> FindIdentifierWords(string identifier)
	{
		ArgumentNullException.ThrowIfNull(identifier);

		List<string> segments = [];

		foreach (ValueMatch run in WordRunRegex().EnumerateMatches(identifier))
		{
			segments.AddRange(SplitSegments(identifier.Substring(run.Index, run.Length)));
		}

		return MatchSegments(segments);
	}

	/// <summary>
	/// Finds every vocabulary word in the declaration identifiers and string literals of a file.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <returns>One hit per occurrence, in source order; empty when the file is clean.</returns>
	public static IReadOnlyList<PurityHit> FindHits(CSharpSourceFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		List<(SyntaxToken Token, PurityOrigin Origin)> tokens = [];
		SyntaxNode root = file.Tree.GetRoot();

		foreach (SyntaxNode node in root.DescendantNodes())
		{
			foreach (SyntaxToken token in DeclaredIdentifiers(node))
			{
				if (!token.IsMissing && token.IsKind(SyntaxKind.IdentifierToken))
				{
					tokens.Add((token, PurityOrigin.Declaration));
				}
			}
		}

		foreach (SyntaxToken token in root.DescendantTokens())
		{
			if (IsStringLiteral(token))
			{
				tokens.Add((token, PurityOrigin.Literal));
			}
		}

		List<PurityHit> hits = [];

		foreach ((SyntaxToken token, PurityOrigin origin) in tokens.OrderBy(static pair => pair.Token.SpanStart))
		{
			int line = token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

			IReadOnlyList<string> words = origin == PurityOrigin.Declaration ? FindIdentifierWords(token.ValueText) : FindWords(token.ValueText);

			foreach (string word in words)
			{
				hits.Add(new PurityHit(line, word, _classes[word], origin));
			}
		}

		return hits;
	}

	/// <summary>
	/// Judges the scanned files against the allow-list.
	/// </summary>
	/// <param name="files">The parsed C# files below <see cref="SCAN_ROOT"/>.</param>
	/// <param name="allowances">The allow-list.</param>
	/// <returns>
	/// For a file that has no entry or exceeds its entry, one finding per hit up to <see cref="MAX_FINDINGS_PER_FILE"/> and one
	/// finding that counts the rest; one finding for a file that holds fewer hits than its entry; and one finding for an entry
	/// whose file is not among the scanned sources.
	/// </returns>
	public static IReadOnlyList<SourceViolation> Scan(IReadOnlyList<CSharpSourceFile> files, IReadOnlyList<PurityAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(allowances);

		Dictionary<string, PurityAllowance> entries = new(StringComparer.Ordinal);

		foreach (PurityAllowance allowance in allowances)
		{
			entries.TryAdd(allowance.Path, allowance);
		}

		List<SourceViolation> violations = [];
		HashSet<string> scanned = new(StringComparer.Ordinal);

		foreach (CSharpSourceFile file in files)
		{
			scanned.Add(file.RelativePath);
			IReadOnlyList<PurityHit> hits = FindHits(file);

			if (!entries.TryGetValue(file.RelativePath, out PurityAllowance? entry))
			{
				if (hits.Count > 0)
				{
					violations.AddRange(Describe(file.RelativePath, hits, "no allow-list entry covers this file"));
				}
			}
			else if (hits.Count > entry.MaxHits)
			{
				violations.AddRange(Describe(file.RelativePath, hits, $"{hits.Count} hits, but its allow-list entry tolerates {entry.MaxHits} and may only shrink"));
			}
			else if (hits.Count < entry.MaxHits)
			{
				violations.Add(new SourceViolation(
					file.RelativePath,
					0,
					LIST_CHECK,
					hits.Count == 0
						? $"the file has no hit left but its entry tolerates {entry.MaxHits}; remove it"
						: $"the file has {hits.Count} hit(s) but its entry tolerates {entry.MaxHits}; lower the entry to {hits.Count}"));
			}
		}

		violations.AddRange(
			entries.Values
				.Where(entry => !scanned.Contains(entry.Path))
				.Select(static entry => new SourceViolation(entry.Path, 0, LIST_CHECK, "the listed file is not among the scanned sources; remove the entry")));

		return violations;
	}

	/// <summary>
	/// Fails when the scan found no C# file below the root.
	/// </summary>
	/// <param name="scannedPaths">The repository-relative paths of the files that the scan found.</param>
	/// <returns>One finding when the root holds no scanned file; otherwise empty.</returns>
	public static IReadOnlyList<SourceViolation> FindEmptyScanRoot(IReadOnlyCollection<string> scannedPaths)
	{
		ArgumentNullException.ThrowIfNull(scannedPaths);

		return scannedPaths.Any(static path => path.StartsWith(SCAN_ROOT + "/", StringComparison.Ordinal))
			? []
			: [new SourceViolation(SCAN_ROOT, 0, SCOPE_CHECK, "no C# file was scanned below this folder, so the rule would pass on an empty set")];
	}

	/// <summary>
	/// Checks the vocabulary itself: lower-case words of letters and digits, each with a reason and each found by the matcher
	/// as exactly itself, no duplicate, and no excluded word that is also vocabulary.
	/// </summary>
	/// <param name="vocabulary">The words to check; <see langword="null"/> checks <see cref="Vocabulary"/>.</param>
	/// <param name="excluded">The excluded words to check; <see langword="null"/> checks <see cref="ExcludedWords"/>.</param>
	/// <returns>One finding per malformed word.</returns>
	public static IReadOnlyList<SourceViolation> CheckVocabulary(IReadOnlyList<PurityWord>? vocabulary = null, IReadOnlyList<ExcludedWord>? excluded = null)
	{
		IReadOnlyList<PurityWord> words = vocabulary ?? Vocabulary;
		IReadOnlyList<ExcludedWord> excludedWords = excluded ?? ExcludedWords;
		HashSet<string> known = new(words.Select(static entry => entry.Word), StringComparer.OrdinalIgnoreCase);
		List<SourceViolation> violations = [];

		foreach (PurityWord entry in words)
		{
			if (entry.Word.Length == 0 || !entry.Word.All(static character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character)))
			{
				violations.Add(new SourceViolation(entry.Word, 0, LIST_CHECK, "a vocabulary word is lower-case letters and digits"));
			}
			else if (!FindWords(entry.Word).SequenceEqual([entry.Word], StringComparer.Ordinal))
			{
				violations.Add(new SourceViolation(entry.Word, 0, LIST_CHECK, "the matcher does not find this vocabulary word as exactly itself"));
			}

			if (string.IsNullOrWhiteSpace(entry.Reason))
			{
				violations.Add(new SourceViolation(entry.Word, 0, LIST_CHECK, "a vocabulary word needs a reason"));
			}
		}

		foreach (ExcludedWord entry in excludedWords)
		{
			if (string.IsNullOrWhiteSpace(entry.Reason))
			{
				violations.Add(new SourceViolation(entry.Word, 0, LIST_CHECK, "an excluded word needs a reason"));
			}

			if (known.Contains(entry.Word))
			{
				violations.Add(new SourceViolation(entry.Word, 0, LIST_CHECK, "an excluded word is also vocabulary"));
			}
		}

		violations.AddRange(
			words
				.Select(static entry => entry.Word)
				.Concat(excludedWords.Select(static entry => entry.Word))
				.GroupBy(static word => word, StringComparer.Ordinal)
				.Where(static group => group.Count() > 1)
				.Select(static group => new SourceViolation(group.Key, 0, LIST_CHECK, "the word is listed more than once")));

		return violations;
	}

	/// <summary>
	/// Checks the structure of the allow-list: a path of a C# file below the scan root, at least one hit, a remover label and a
	/// reason that a person wrote, and a unique path.
	/// </summary>
	/// <param name="allowances">The allow-list.</param>
	/// <returns>One finding per malformed entry.</returns>
	public static IReadOnlyList<SourceViolation> CheckList(IReadOnlyList<PurityAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(allowances);

		List<SourceViolation> violations = [];

		foreach (PurityAllowance entry in allowances)
		{
			if (!entry.Path.StartsWith(SCAN_ROOT + "/", StringComparison.Ordinal) || !entry.Path.EndsWith(".cs", StringComparison.Ordinal))
			{
				violations.Add(new SourceViolation(entry.Path, 0, LIST_CHECK, $"an entry names a C# file below {SCAN_ROOT}"));
			}

			if (entry.MaxHits < 1)
			{
				violations.Add(new SourceViolation(entry.Path, 0, LIST_CHECK, "an entry tolerates at least one hit; a clean file has no entry"));
			}

			if (!IsWritten(entry.Remover))
			{
				violations.Add(new SourceViolation(entry.Path, 0, LIST_CHECK, "an entry needs a neutral remover label (a target project or a short description)"));
			}

			if (!IsWritten(entry.Reason))
			{
				violations.Add(new SourceViolation(entry.Path, 0, LIST_CHECK, "an entry needs a reason"));
			}
		}

		violations.AddRange(
			allowances
				.GroupBy(static entry => entry.Path, StringComparer.Ordinal)
				.Where(static group => group.Count() > 1)
				.Select(static group => new SourceViolation(group.Key, 0, LIST_CHECK, "the path is listed more than once")));

		return violations;
	}

	/// <summary>
	/// Checks the structure of a budget: a name and a reason per entry, a remover label that a person wrote when there is one,
	/// and a unique name.
	/// </summary>
	/// <param name="check">The check name that the findings carry.</param>
	/// <param name="budget">The budget.</param>
	/// <returns>One finding per malformed entry.</returns>
	public static IReadOnlyList<SourceViolation> CheckBudgetList(string check, IReadOnlyList<PurityBudgetEntry> budget)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(check);
		ArgumentNullException.ThrowIfNull(budget);

		List<SourceViolation> violations = [];

		foreach (PurityBudgetEntry entry in budget)
		{
			if (string.IsNullOrWhiteSpace(entry.Name))
			{
				violations.Add(new SourceViolation(entry.Name, 0, check, "an entry needs a name"));
			}

			if (!IsWritten(entry.Reason))
			{
				violations.Add(new SourceViolation(entry.Name, 0, check, "an entry needs a reason"));
			}

			if (entry.Remover is not null && !IsWritten(entry.Remover))
			{
				violations.Add(new SourceViolation(entry.Name, 0, check, "a remover label is a neutral label that a person wrote; leave it out for a lasting entry"));
			}
		}

		violations.AddRange(
			budget
				.GroupBy(static entry => entry.Name, StringComparer.Ordinal)
				.Where(static group => group.Count() > 1)
				.Select(group => new SourceViolation(group.Key, 0, check, "the name is listed more than once")));

		return violations;
	}

	/// <summary>
	/// Lists the top-level and second-level folders of the core from the tracked paths below it.
	/// </summary>
	/// <param name="trackedPaths">The repository-relative paths of the tracked files; paths outside the scan root are ignored.</param>
	/// <returns>The folders relative to the scan root, in ordinal order: <c>Drivers</c> and <c>Drivers/Platforms</c>, never a deeper one.</returns>
	public static IReadOnlyList<string> FindFolders(IEnumerable<string> trackedPaths)
	{
		ArgumentNullException.ThrowIfNull(trackedPaths);

		HashSet<string> folders = new(StringComparer.Ordinal);

		foreach (string path in trackedPaths.Where(static path => path.StartsWith(SCAN_ROOT + "/", StringComparison.Ordinal)))
		{
			string[] segments = path[(SCAN_ROOT.Length + 1)..].Split('/');

			if (segments.Length >= 2)
			{
				folders.Add(segments[0]);
			}

			if (segments.Length >= 3)
			{
				folders.Add(segments[0] + "/" + segments[1]);
			}
		}

		return [.. folders.Order(StringComparer.Ordinal)];
	}

	/// <summary>
	/// Reads the grants of a project or props document: the <c>InternalsVisibleTo</c> items and the <c>AssemblyAttribute</c>
	/// items of the <c>InternalsVisibleTo</c> attribute type, which generate the same assembly attribute.
	/// </summary>
	/// <param name="document">The parsed XML document.</param>
	/// <returns>The assembly names in document order, with <c>$(...)</c> property references removed and semicolon-separated lists expanded.</returns>
	public static IReadOnlyList<string> ReadGrants(XDocument document)
	{
		ArgumentNullException.ThrowIfNull(document);

		return
		[
			.. document
				.Descendants()
				.SelectMany(ReadGrantNames)
				.Select(static include => PropertyReferenceRegex().Replace(include, string.Empty).Trim())
				.Where(static name => name.Length > 0),
		];
	}

	/// <summary>
	/// Finds the grants that source files make with an assembly-level <c>InternalsVisibleTo</c> attribute.
	/// </summary>
	/// <param name="files">The parsed files.</param>
	/// <returns>The assembly names in file and source order; an argument that is not a string literal is returned as its source text, so no budget entry matches it.</returns>
	public static IReadOnlyList<string> FindAssemblyGrants(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		List<string> grants = [];

		foreach (CSharpSourceFile file in files)
		{
			foreach (AttributeListSyntax list in file.Tree.GetRoot().DescendantNodes().OfType<AttributeListSyntax>())
			{
				if (list.Target is null || !list.Target.Identifier.IsKind(SyntaxKind.AssemblyKeyword))
				{
					continue;
				}

				foreach (AttributeSyntax attribute in list.Attributes)
				{
					string name = attribute.Name switch
					{
						QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
						SimpleNameSyntax simple => simple.Identifier.ValueText,
						_ => attribute.Name.ToString(),
					};

					if (name is not ("InternalsVisibleTo" or "InternalsVisibleToAttribute"))
					{
						continue;
					}

					ExpressionSyntax? argument = attribute.ArgumentList?.Arguments.FirstOrDefault()?.Expression;
					grants.Add(argument is LiteralExpressionSyntax literal ? literal.Token.ValueText : argument?.ToString() ?? string.Empty);
				}
			}
		}

		return grants;
	}

	/// <summary>
	/// Compares the folders of the core with the recorded folders.
	/// </summary>
	/// <param name="folders">The folders found by <see cref="FindFolders"/>.</param>
	/// <param name="budget">The recorded folders.</param>
	/// <returns>One finding per folder that is not recorded, and one per recorded folder that no longer exists.</returns>
	public static IReadOnlyList<SourceViolation> CheckFolders(IEnumerable<string> folders, IReadOnlyList<PurityBudgetEntry> budget) =>
		CheckBudget(FOLDERS_CHECK, "folder", folders, budget, StringComparer.Ordinal, static name => $"{SCAN_ROOT}/{name}", "put the code in its own project; the budget is not widened");

	/// <summary>
	/// Compares the packages that the core declares with the recorded packages.
	/// </summary>
	/// <param name="packages">The package ids that the core project declares.</param>
	/// <param name="budget">The recorded packages.</param>
	/// <returns>One finding per package that is not recorded, and one per recorded package that is no longer declared.</returns>
	public static IReadOnlyList<SourceViolation> CheckPackages(IEnumerable<string> packages, IReadOnlyList<PurityBudgetEntry> budget) =>
		CheckBudget(PACKAGES_CHECK, "package", packages, budget, StringComparer.OrdinalIgnoreCase, static _ => PROJECT_FILE, "the dependency belongs to a project of its own; the budget is not widened");

	/// <summary>
	/// Compares the <c>InternalsVisibleTo</c> grants of the core with the recorded grants.
	/// </summary>
	/// <param name="grants">The assembly names that the core grants access to.</param>
	/// <param name="budget">The recorded grants.</param>
	/// <returns>One finding per grant that is not recorded, and one per recorded grant that is no longer made.</returns>
	public static IReadOnlyList<SourceViolation> CheckGrants(IEnumerable<string> grants, IReadOnlyList<PurityBudgetEntry> budget) =>
		CheckBudget(GRANTS_CHECK, "grant", grants, budget, StringComparer.OrdinalIgnoreCase, static _ => PROJECT_FILE, "a consumer uses the public surface; the budget is not widened");

	/// <summary>
	/// Renders the report of report mode: the allow-list entries that the current tree needs, ready to paste, the hit totals
	/// per class, origin and word, the difference to the current allow-list, one line of detail per file, and the folders,
	/// packages and grants found.
	/// </summary>
	/// <param name="files">The parsed C# files below <see cref="SCAN_ROOT"/>.</param>
	/// <param name="current">The allow-list in force; its remover labels and reasons are carried over to the entries of the same file.</param>
	/// <param name="folders">The folders found by <see cref="FindFolders"/>.</param>
	/// <param name="packages">The package ids that the core project declares.</param>
	/// <param name="grants">The assembly names that the core grants access to.</param>
	/// <returns>The report text; a new file gets <see cref="UNASSIGNED"/> as remover label and reason, which the list check refuses until a person replaces it.</returns>
	public static string RenderReport(
		IReadOnlyList<CSharpSourceFile> files,
		IReadOnlyList<PurityAllowance> current,
		IReadOnlyCollection<string> folders,
		IReadOnlyCollection<string> packages,
		IReadOnlyCollection<string> grants)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(current);
		ArgumentNullException.ThrowIfNull(folders);
		ArgumentNullException.ThrowIfNull(packages);
		ArgumentNullException.ThrowIfNull(grants);

		SortedDictionary<string, IReadOnlyList<PurityHit>> hitsByFile = new(StringComparer.Ordinal);

		foreach (CSharpSourceFile file in files)
		{
			IReadOnlyList<PurityHit> hits = FindHits(file);

			if (hits.Count > 0)
			{
				hitsByFile[file.RelativePath] = hits;
			}
		}

		Dictionary<string, PurityAllowance> known = new(StringComparer.Ordinal);

		foreach (PurityAllowance allowance in current)
		{
			known.TryAdd(allowance.Path, allowance);
		}

		List<PurityHit> all = [.. hitsByFile.Values.SelectMany(static hits => hits)];
		StringBuilder report = new();

		report.AppendLine("# Core purity report (report mode; nothing here is enforced)");
		report.AppendLine(CultureInfo.InvariantCulture, $"# files {hitsByFile.Count}, hits {all.Count} (vendor {all.Count(static hit => hit.Class == PurityWordClass.Vendor)}, protocol {all.Count(static hit => hit.Class == PurityWordClass.Protocol)}; declarations {all.Count(static hit => hit.Origin == PurityOrigin.Declaration)}, literals {all.Count(static hit => hit.Origin == PurityOrigin.Literal)})");
		report.AppendLine(CultureInfo.InvariantCulture, $"# scanned files {files.Count}");
		report.AppendLine("# hits per word: " + string.Join(", ", all.GroupBy(static hit => hit.Word, StringComparer.Ordinal).OrderByDescending(static group => group.Count()).ThenBy(static group => group.Key, StringComparer.Ordinal).Select(static group => $"{group.Key} {group.Count().ToString(CultureInfo.InvariantCulture)}")));
		report.AppendLine();
		report.AppendLine("# Allow-list entries (paste into CorePurityAllowList.Entries; replace every UNASSIGNED)");

		foreach ((string path, IReadOnlyList<PurityHit> hits) in hitsByFile)
		{
			known.TryGetValue(path, out PurityAllowance? entry);
			report.AppendLine(CultureInfo.InvariantCulture, $"new({Quote(path)}, {hits.Count}, {Quote(entry?.Remover ?? UNASSIGNED)}, {Quote(entry?.Reason ?? UNASSIGNED)}),");
		}

		report.AppendLine();
		report.AppendLine("# Difference to the current allow-list");

		foreach (string path in hitsByFile.Keys.Concat(known.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
		{
			int? before = known.TryGetValue(path, out PurityAllowance? entry) ? entry.MaxHits : null;
			int? after = hitsByFile.TryGetValue(path, out IReadOnlyList<PurityHit>? hits) ? hits.Count : null;

			if (before == after)
			{
				continue;
			}

			report.AppendLine(CultureInfo.InvariantCulture, $"# {path}: {(before is null ? "new" : before.Value.ToString(CultureInfo.InvariantCulture))}{(before is null ? ", " : " -> ")}{(after is null ? "removed" : after.Value.ToString(CultureInfo.InvariantCulture))}");
		}

		report.AppendLine();
		report.AppendLine("# Detail per file: path, hits, words");

		foreach ((string path, IReadOnlyList<PurityHit> hits) in hitsByFile)
		{
			report.AppendLine(CultureInfo.InvariantCulture, $"# {path}\t{hits.Count}\t{string.Join(", ", hits.GroupBy(static hit => hit.Word, StringComparer.Ordinal).OrderBy(static group => group.Key, StringComparer.Ordinal).Select(static group => $"{group.Key}={group.Count().ToString(CultureInfo.InvariantCulture)}"))}");
		}

		report.AppendLine();
		report.AppendLine("# Folders (top level and second level)");
		report.AppendLine("# " + string.Join(", ", folders.Order(StringComparer.Ordinal)));
		report.AppendLine("# Packages");
		report.AppendLine("# " + string.Join(", ", packages.Order(StringComparer.OrdinalIgnoreCase)));
		report.AppendLine("# Grants");
		report.AppendLine("# " + string.Join(", ", grants.Order(StringComparer.OrdinalIgnoreCase)));

		return report.ToString();
	}

	/// <summary>
	/// Creates a vendor vocabulary word.
	/// </summary>
	private static PurityWord Vendor(string word, string reason) => new(word, PurityWordClass.Vendor, reason);

	/// <summary>
	/// Creates a protocol vocabulary word.
	/// </summary>
	private static PurityWord Protocol(string word, string reason) => new(word, PurityWordClass.Protocol, reason);

	/// <summary>
	/// Reports whether a label or reason is text that a person wrote: not blank and not the placeholder of a generated report.
	/// </summary>
	private static bool IsWritten(string text) => !string.IsNullOrWhiteSpace(text) && !string.Equals(text, UNASSIGNED, StringComparison.Ordinal);

	/// <summary>
	/// Renders a string as a C# string literal for the generated entries.
	/// </summary>
	private static string Quote(string text) => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

	/// <summary>
	/// Reads the assembly names that one project element grants: the <c>Include</c> list of an <c>InternalsVisibleTo</c> item, or
	/// the first constructor argument of an <c>AssemblyAttribute</c> item of that attribute type (an attribute or a child
	/// element named <c>_Parameter1</c>).
	/// </summary>
	private static IEnumerable<string> ReadGrantNames(XElement element)
	{
		string? include = element.Attribute("Include")?.Value;

		switch (element.Name.LocalName)
		{
			case "InternalsVisibleTo":
				return (include ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			case "AssemblyAttribute" when include is not null && IsGrantAttributeType(include.Trim()):
				return [element.Attribute("_Parameter1")?.Value ?? element.Elements().FirstOrDefault(static child => child.Name.LocalName == "_Parameter1")?.Value ?? string.Empty];
			default:
				return [];
		}
	}

	/// <summary>
	/// Reports whether a type name is the <c>InternalsVisibleTo</c> attribute, qualified or not, with or without the suffix.
	/// </summary>
	private static bool IsGrantAttributeType(string typeName) =>
		typeName[(typeName.LastIndexOf('.') + 1)..] is "InternalsVisibleTo" or "InternalsVisibleToAttribute";

	/// <summary>
	/// Compares the names found in the core with a recorded budget.
	/// </summary>
	private static List<SourceViolation> CheckBudget(
		string check,
		string subject,
		IEnumerable<string> actual,
		IReadOnlyList<PurityBudgetEntry> budget,
		StringComparer comparer,
		Func<string, string> locate,
		string advice)
	{
		ArgumentNullException.ThrowIfNull(actual);
		ArgumentNullException.ThrowIfNull(budget);

		HashSet<string> present = new(actual, comparer);
		HashSet<string> recorded = new(budget.Select(static entry => entry.Name), comparer);
		List<SourceViolation> violations = [];

		violations.AddRange(
			present
				.Where(name => !recorded.Contains(name))
				.Order(StringComparer.Ordinal)
				.Select(name => new SourceViolation(locate(name), 0, check, $"the {subject} '{name}' is not in the recorded set: {advice}")));

		violations.AddRange(
			recorded
				.Where(name => !present.Contains(name))
				.Order(StringComparer.Ordinal)
				.Select(name => new SourceViolation(locate(name), 0, check, $"the recorded {subject} '{name}' no longer exists; remove the entry")));

		return violations;
	}

	/// <summary>
	/// Renders the findings of one file: one per hit, at most <see cref="MAX_FINDINGS_PER_FILE"/>, then one for the rest. A
	/// finding names the vocabulary word and where it sits, never the identifier or the literal.
	/// </summary>
	private static IEnumerable<SourceViolation> Describe(string path, IReadOnlyList<PurityHit> hits, string why)
	{
		foreach (PurityHit hit in hits.Take(MAX_FINDINGS_PER_FILE))
		{
			string kind = hit.Class == PurityWordClass.Vendor ? "vendor" : "protocol";
			string place = hit.Origin == PurityOrigin.Declaration ? "a declaration" : "a string literal";

			yield return new SourceViolation(path, hit.Line, VOCABULARY_CHECK, $"the {kind} word '{hit.Word}' in {place} ({why})");
		}

		if (hits.Count > MAX_FINDINGS_PER_FILE)
		{
			yield return new SourceViolation(path, 0, VOCABULARY_CHECK, $"... and {hits.Count - MAX_FINDINGS_PER_FILE} more hit(s) in this file");
		}
	}

	/// <summary>
	/// Walks a segment list and collects the vocabulary words: at each position the longest concatenation wins and its segments
	/// are used up.
	/// </summary>
	private static List<string> MatchSegments(List<string> segments)
	{
		List<string> words = [];
		int index = 0;

		while (index < segments.Count)
		{
			int length = MatchAt(segments, index, out string? word);

			if (length > 0)
			{
				words.Add(word!);
				index += length;
			}
			else
			{
				index++;
			}
		}

		return words;
	}

	/// <summary>
	/// Finds the longest run of consecutive segments, starting at an index, whose concatenation is a vocabulary word.
	/// </summary>
	private static int MatchAt(List<string> segments, int index, out string? word)
	{
		int best = 0;
		word = null;
		string joined = string.Empty;

		for (int count = 1; index + count <= segments.Count; count++)
		{
			joined += segments[index + count - 1];

			if (joined.Length > _longestWord)
			{
				break;
			}

			if (_words.TryGetValue(joined, out string? match))
			{
				best = count;
				word = match;
			}
		}

		return best;
	}

	/// <summary>
	/// Splits a run of letters and digits into segments: before an upper-case letter that follows a lower-case one, before the
	/// last capital of an acronym that is followed by a lower-case letter, and at every switch between letters and digits.
	/// </summary>
	private static List<string> SplitSegments(string run)
	{
		List<string> segments = [];
		int start = 0;

		for (int position = 1; position <= run.Length; position++)
		{
			if (position != run.Length && !IsBoundary(run, position))
			{
				continue;
			}

			segments.Add(run[start..position]);
			start = position;
		}

		return segments;
	}

	/// <summary>
	/// Reports whether a segment of a run ends before a position.
	/// </summary>
	private static bool IsBoundary(string run, int position)
	{
		char previous = run[position - 1];
		char current = run[position];

		if (char.IsLower(previous) && char.IsUpper(current))
		{
			return true;
		}

		if (char.IsUpper(previous) && char.IsUpper(current) && position + 1 < run.Length && char.IsLower(run[position + 1]))
		{
			return true;
		}

		return char.IsLetter(previous) != char.IsLetter(current);
	}

	/// <summary>
	/// Reports whether a token is the text of a string literal in any of its forms.
	/// </summary>
	private static bool IsStringLiteral(SyntaxToken token) =>
		token.Kind() is SyntaxKind.StringLiteralToken
			or SyntaxKind.SingleLineRawStringLiteralToken
			or SyntaxKind.MultiLineRawStringLiteralToken
			or SyntaxKind.Utf8StringLiteralToken
			or SyntaxKind.Utf8SingleLineRawStringLiteralToken
			or SyntaxKind.Utf8MultiLineRawStringLiteralToken
			or SyntaxKind.InterpolatedStringTextToken;

	/// <summary>
	/// Gets the identifier tokens that a node declares. A constructor or a finalizer declares nothing: its name repeats the type.
	/// </summary>
	private static IEnumerable<SyntaxToken> DeclaredIdentifiers(SyntaxNode node)
	{
		switch (node)
		{
			case BaseNamespaceDeclarationSyntax declaration:
				foreach (SyntaxToken token in declaration.Name.DescendantTokens())
				{
					yield return token;
				}

				break;
			case BaseTypeDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case DelegateDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case EnumMemberDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case MethodDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case LocalFunctionStatementSyntax declaration:
				yield return declaration.Identifier;
				break;
			case PropertyDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case EventDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case VariableDeclaratorSyntax declaration:
				yield return declaration.Identifier;
				break;
			case ParameterSyntax declaration:
				yield return declaration.Identifier;
				break;
			case TypeParameterSyntax declaration:
				yield return declaration.Identifier;
				break;
			case ForEachStatementSyntax declaration:
				yield return declaration.Identifier;
				break;
			case SingleVariableDesignationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case CatchDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case FromClauseSyntax declaration:
				yield return declaration.Identifier;
				break;
			case LetClauseSyntax declaration:
				yield return declaration.Identifier;
				break;
			case JoinClauseSyntax declaration:
				yield return declaration.Identifier;
				break;
			case JoinIntoClauseSyntax declaration:
				yield return declaration.Identifier;
				break;
			case QueryContinuationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case TupleElementSyntax declaration:
				yield return declaration.Identifier;
				break;
			case UsingDirectiveSyntax { Alias: { } alias }:
				yield return alias.Name.Identifier;
				break;
			case ExternAliasDirectiveSyntax declaration:
				yield return declaration.Identifier;
				break;
			case LabeledStatementSyntax declaration:
				yield return declaration.Identifier;
				break;
			case AnonymousObjectMemberDeclaratorSyntax { NameEquals: { } nameEquals }:
				yield return nameEquals.Name.Identifier;
				break;
		}
	}

	/// <summary>
	/// Matches a run of letters and digits.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex WordRunRegex();

	/// <summary>
	/// Matches an MSBuild property reference such as <c>$(AssemblyNamePrefix)</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\$\([^)]*\)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex PropertyReferenceRegex();
}
