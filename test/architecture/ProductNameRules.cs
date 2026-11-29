// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Architecture;

/// <summary>
/// The kind of exemption an allow-list entry grants from the product-name policy.
/// </summary>
internal enum AllowanceKind
{
	/// <summary>
	/// A folder of third-party originals or of data converted from them, kept byte-identical (the NetTiller template bundle, the
	/// conformance fixtures). The folder is not read for names; its content hash is verified instead. Permanent.
	/// </summary>
	Vendored = 0,

	/// <summary>
	/// A file whose content states a fact about a device or about the origin of data that names a product, so the name belongs
	/// there. The occurrences are counted, so the file cannot grow. Permanent.
	/// </summary>
	DeviceData = 1,

	/// <summary>
	/// The policy's own data and samples, which have to name the products they ban. Permanent.
	/// </summary>
	Policy = 2,

	/// <summary>
	/// Text that a rewrite in progress has not reached yet. The entry states the condition after which it must be gone, counts
	/// the occurrences so that the file can only shrink, and is removed by the change that fulfils the condition.
	/// </summary>
	TimeBoxed = 3,
}

/// <summary>
/// One entry of the product-name allow-list.
/// </summary>
/// <param name="Path">A repository-relative file path, or a folder path ending in <c>/**</c>.</param>
/// <param name="Kind">The exemption it grants.</param>
/// <param name="Owner">The component or team that is responsible for the entry and removes it when it ends.</param>
/// <param name="Reason">Why the names are tolerated here.</param>
/// <param name="EndCondition">For a <see cref="AllowanceKind.TimeBoxed"/> entry, the event after which it must be removed; otherwise <see langword="null"/>.</param>
/// <param name="MaxHits">For a file entry, the number of occurrences it tolerates; more fails, so the file cannot grow. 0 means no limit.</param>
/// <param name="AllowedNames">The only banned names the covered files may contain, in lower case; a file that names another product fails. Empty means any name.</param>
/// <param name="Sha256">For a <see cref="AllowanceKind.Vendored"/> folder, the expected content hash (see <see cref="ProductNameRules.HashFolder"/>).</param>
internal sealed record ProductNameAllowance(
	string Path,
	AllowanceKind Kind,
	string Owner,
	string Reason,
	string? EndCondition = null,
	int MaxHits = 0,
	ImmutableArray<string> AllowedNames = default,
	string? Sha256 = null)
{
	/// <summary>
	/// Determines whether this entry covers a repository-relative path.
	/// </summary>
	/// <param name="path">The path to test.</param>
	/// <returns><see langword="true"/> when the entry is that file or a folder entry above it.</returns>
	public bool Covers(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		return Path.EndsWith("/**", StringComparison.Ordinal)
			? path.StartsWith(Path[..^2], StringComparison.Ordinal)
			: string.Equals(path, Path, StringComparison.Ordinal);
	}

	/// <summary>
	/// Determines whether this entry tolerates a banned name.
	/// </summary>
	/// <param name="name">The banned name, in lower case.</param>
	/// <returns><see langword="true"/> when the entry names no restriction or lists the name.</returns>
	public bool Tolerates(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		return AllowedNames.IsDefaultOrEmpty || AllowedNames.Contains(name, StringComparer.Ordinal);
	}
}

/// <summary>
/// A file handed to the product-name rule.
/// </summary>
/// <param name="Path">The repository-relative path.</param>
/// <param name="Text">The UTF-8 text, or <see langword="null"/> for a binary file (only its name is scanned).</param>
internal sealed record ScannedFile(string Path, string? Text);

/// <summary>
/// The product-name rule as pure functions over files and an allow-list, so that a test can feed it a sample holding a
/// deliberate violation and prove that the rule fails.
/// </summary>
/// <remarks>
/// <para>
/// A file is clean when neither its path nor its text names a banned product. A file with names is tolerated only when an
/// allow-list entry covers it, and then only up to the entry's limits. The rule is symmetrical: an entry that no file needs
/// any more is itself a violation, so the list shrinks with the code and cannot go stale.
/// </para>
/// </remarks>
internal static class ProductNameRules
{
	/// <summary>
	/// The rule name shown in findings about a file.
	/// </summary>
	public const string FILE_RULE = "product-name";

	/// <summary>
	/// The rule name shown in findings about the allow-list itself.
	/// </summary>
	public const string LIST_RULE = "product-name allow-list";

	/// <summary>
	/// The most findings reported for one file; the rest are counted in one more finding.
	/// </summary>
	private const int MAX_FINDINGS_PER_FILE = 8;

	/// <summary>
	/// The longest part of a source line that a finding quotes.
	/// </summary>
	private const int MAX_QUOTED_LENGTH = 110;

	/// <summary>
	/// The length of a SHA-256 hash in hexadecimal digits.
	/// </summary>
	private const int SHA256_HEX_LENGTH = 64;

	/// <summary>
	/// Scans files against an allow-list.
	/// </summary>
	/// <param name="files">The files to scan.</param>
	/// <param name="allowances">The allow-list.</param>
	/// <returns>One finding per unlisted occurrence, per file that outgrew its entry, and per entry no file needs.</returns>
	public static IReadOnlyList<SourceViolation> Scan(IEnumerable<ScannedFile> files, IReadOnlyList<ProductNameAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(allowances);

		List<SourceViolation> violations = [];
		HashSet<ProductNameAllowance> used = [];
		List<ProductNameAllowance> vendored = [.. allowances.Where(static entry => entry.Kind == AllowanceKind.Vendored)];
		List<ProductNameAllowance> scanned = [.. allowances.Where(static entry => entry.Kind != AllowanceKind.Vendored)];

		foreach (ScannedFile file in files)
		{
			if (vendored.Find(entry => entry.Covers(file.Path)) is { } folder)
			{
				used.Add(folder);
				continue;
			}

			IReadOnlyList<NameHit> nameHits = ProductNameMatcher.Find(file.Path);
			IReadOnlyList<NameHit> textHits = file.Text is null ? [] : ProductNameMatcher.Find(file.Text);

			if (nameHits.Count == 0 && textHits.Count == 0)
			{
				continue;
			}

			ProductNameAllowance? entry = scanned.Find(candidate => candidate.Covers(file.Path));

			if (entry is null)
			{
				violations.AddRange(Describe(file, nameHits, textHits, "no allow-list entry covers this file"));
				continue;
			}

			used.Add(entry);

			IReadOnlyList<NameHit> foreignNames = [.. nameHits.Where(hit => !entry.Tolerates(hit.Name))];
			IReadOnlyList<NameHit> foreignText = [.. textHits.Where(hit => !entry.Tolerates(hit.Name))];

			if (foreignNames.Count + foreignText.Count > 0)
			{
				violations.AddRange(Describe(
					file,
					foreignNames,
					foreignText,
					$"its allow-list entry tolerates only {string.Join(", ", entry.AllowedNames)}"));
			}

			IReadOnlyList<NameHit> toleratedNames = [.. nameHits.Where(hit => entry.Tolerates(hit.Name))];
			IReadOnlyList<NameHit> toleratedText = [.. textHits.Where(hit => entry.Tolerates(hit.Name))];
			int total = toleratedNames.Count + toleratedText.Count;

			if (entry.MaxHits > 0 && total > entry.MaxHits)
			{
				violations.AddRange(Describe(
					file,
					toleratedNames,
					toleratedText,
					$"{total} occurrences, but its allow-list entry tolerates {entry.MaxHits} and may only shrink"));
			}
		}

		violations.AddRange(
			allowances
				.Where(entry => !used.Contains(entry))
				.Select(static entry => new SourceViolation(
					entry.Path,
					0,
					LIST_RULE,
					$"the {entry.Kind} entry (owner {entry.Owner}) covers no file that still needs it; remove it")));

		return violations;
	}

	/// <summary>
	/// Computes the content hash of a folder: SHA-256 over the relative path, length and bytes of every file in ordinal
	/// path order. Any edit, addition, removal or rename changes it.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="folder">The repository-relative folder.</param>
	/// <returns>The upper-case hexadecimal hash, or <see langword="null"/> when the folder holds no file.</returns>
	public static string? HashFolder(string repositoryRoot, string folder)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentException.ThrowIfNullOrWhiteSpace(folder);

		IReadOnlyList<string> files = RepositoryFiles.Enumerate(repositoryRoot, folder);

		if (files.Count == 0)
		{
			return null;
		}

		using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

		foreach (string path in files)
		{
			byte[] content = File.ReadAllBytes(Path.Combine(repositoryRoot, path.Replace('/', Path.DirectorySeparatorChar)));
			hash.AppendData(Encoding.UTF8.GetBytes(path[folder.Length..]));
			hash.AppendData([0]);
			hash.AppendData(Encoding.ASCII.GetBytes(content.Length.ToString(CultureInfo.InvariantCulture)));
			hash.AppendData([0]);
			hash.AppendData(content);
			hash.AppendData([0]);
		}

		return Convert.ToHexString(hash.GetHashAndReset());
	}

	/// <summary>
	/// Checks the structure of the allow-list itself: an owner, a reason and a unique path per entry, the content hash on
	/// vendored folders only, an end condition and a limit on time-boxed entries only, allowed names that are banned names,
	/// and policy entries only for the policy's own files.
	/// </summary>
	/// <param name="allowances">The allow-list.</param>
	/// <returns>One finding per malformed entry.</returns>
	public static IReadOnlyList<SourceViolation> CheckList(IReadOnlyList<ProductNameAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(allowances);

		List<SourceViolation> violations = [];

		foreach (ProductNameAllowance entry in allowances)
		{
			if (string.IsNullOrWhiteSpace(entry.Path) || string.IsNullOrWhiteSpace(entry.Owner) || string.IsNullOrWhiteSpace(entry.Reason))
			{
				violations.Add(new SourceViolation(entry.Path, 0, LIST_RULE, "an entry needs a path, an owner and a reason"));
			}

			bool isFolder = entry.Path.EndsWith("/**", StringComparison.Ordinal);

			if (entry.Kind == AllowanceKind.Vendored && !isFolder)
			{
				violations.Add(new SourceViolation(entry.Path, 0, LIST_RULE, "a vendored entry covers a folder (a path ending in /**)"));
			}

			if ((entry.Kind == AllowanceKind.Vendored) != (entry.Sha256 is not null))
			{
				violations.Add(new SourceViolation(entry.Path, 0, LIST_RULE, "exactly the vendored entries carry a content hash"));
			}

			if (entry.Sha256 is not null && (entry.Sha256.Length != SHA256_HEX_LENGTH || !entry.Sha256.All(char.IsAsciiHexDigitUpper)))
			{
				violations.Add(new SourceViolation(entry.Path, 0, LIST_RULE, "the content hash is not 64 upper-case hexadecimal digits"));
			}

			if ((entry.Kind == AllowanceKind.TimeBoxed) != !string.IsNullOrWhiteSpace(entry.EndCondition))
			{
				violations.Add(new SourceViolation(entry.Path, 0, LIST_RULE, "exactly the time-boxed entries state the condition after which they must be removed"));
			}

			if (entry.Kind == AllowanceKind.TimeBoxed && entry.MaxHits <= 0)
			{
				violations.Add(new SourceViolation(entry.Path, 0, LIST_RULE, "a time-boxed entry counts its occurrences (MaxHits above 0), so that the file can only shrink"));
			}

			if (!entry.AllowedNames.IsDefaultOrEmpty && entry.AllowedNames.Any(static name => !ProductNameMatcher.Names.Contains(name, StringComparer.Ordinal)))
			{
				violations.Add(new SourceViolation(entry.Path, 0, LIST_RULE, "an allowed name is not a banned name in lower case"));
			}

			if (entry.Kind == AllowanceKind.Policy && !entry.Path.StartsWith("test/architecture/", StringComparison.Ordinal))
			{
				violations.Add(new SourceViolation(entry.Path, 0, LIST_RULE, "a policy entry covers a file of the architecture tests only"));
			}
		}

		violations.AddRange(
			allowances
				.GroupBy(static entry => entry.Path, StringComparer.Ordinal)
				.Where(static group => group.Count() > 1)
				.Select(static group => new SourceViolation(group.Key, 0, LIST_RULE, "the path is listed more than once")));

		return violations;
	}

	private static IEnumerable<SourceViolation> Describe(ScannedFile file, IReadOnlyList<NameHit> nameHits, IReadOnlyList<NameHit> textHits, string why)
	{
		foreach (NameHit hit in nameHits)
		{
			yield return new SourceViolation(file.Path, 0, FILE_RULE, $"the file name contains '{hit.Name}': {why}");
		}

		if (file.Text is null || textHits.Count == 0)
		{
			yield break;
		}

		int line = 1;
		int position = 0;

		foreach (NameHit hit in textHits.OrderBy(static hit => hit.Index).Take(MAX_FINDINGS_PER_FILE))
		{
			for (; position < hit.Index; position++)
			{
				if (file.Text[position] == '\n')
				{
					line++;
				}
			}

			int start = file.Text.LastIndexOf('\n', Math.Max(0, hit.Index - 1)) + 1;
			int end = file.Text.IndexOf('\n', hit.Index);
			string snippet = file.Text[start..(end < 0 ? file.Text.Length : end)].Trim();

			yield return new SourceViolation(
				file.Path,
				line,
				FILE_RULE,
				$"'{hit.Name}' ({why}): {(snippet.Length > MAX_QUOTED_LENGTH ? snippet[..MAX_QUOTED_LENGTH] + "..." : snippet)}");
		}

		if (textHits.Count > MAX_FINDINGS_PER_FILE)
		{
			yield return new SourceViolation(file.Path, 0, FILE_RULE, $"... and {textHits.Count - MAX_FINDINGS_PER_FILE} more occurrence(s) in this file");
		}
	}
}
