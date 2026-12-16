// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

internal static partial class CorePurityRules
{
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
}
