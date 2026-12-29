// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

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
/// <param name="MaxHits">The number of hits the file may hold; more fails, fewer fails too, and a raise needs the maintainer's decision.</param>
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
/// protocol name from the core therefore lowers or deletes its entries in the same commit, and only the maintainer's
/// decision adds or raises one. Findings name the file, the line and the check and give the vocabulary word; they never quote the literal. A file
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
		Protocol("gnoi", "gNOI management protocol: a protocol capability is a protocol package, never a core name."),
		Protocol("grpc", "gRPC transport of the management protocols: it belongs to their protocol packages, never to the core."),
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
}
