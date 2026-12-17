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
}
