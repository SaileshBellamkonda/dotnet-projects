// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The tracing rule of the Durable Task stack: no code of the DTFx projects, of the Durable Task layers of the products or of
/// the samples switches on the engine's distributed-tracing correlation.
/// </summary>
/// <remarks>
/// <para>
/// <c>DurableTask.Core</c> has a global correlation setting (<c>CorrelationSettings.Current.EnableDistributedTracing</c>). The
/// hosting package pinned for this repository is not validated with it switched on, so the setting stays at its default (off) and
/// trace context reaches the activities through the application's own instruments instead. The rule fails on any mention of the
/// setting or of its settings type in code: reading it would be harmless, but nothing here has a reason to name it, and a
/// mention is the first step towards switching it on.
/// </para>
/// <para>
/// To scan more code, add its repository-relative folder to <see cref="ScannedPaths"/>. A folder covers everything below it, and a <c>**</c> segment stands for any number of folders (none included), so the
/// Durable Task layers of every pack are scanned without an entry of their own.
/// </para>
/// </remarks>
internal static partial class DTFxTracingRules
{
	/// <summary>
	/// The name that findings of this rule start with; the id of the pattern that matched follows it.
	/// </summary>
	public const string RULE = "DTFx tracing";

	/// <summary>
	/// The folders that the rule scans, each covering everything below it.
	/// </summary>
	public static readonly ImmutableArray<string> ScannedPaths =
	[
		"src/dtfx",
		"src/nettiller/**/DTFx",
		"src/servicenow/**/DTFx",
		"samples",
	];

	/// <summary>
	/// Gets the forbidden constructs.
	/// </summary>
	public static IReadOnlyList<BannedPattern> Patterns { get; } =
	[
		new("enable-distributed-tracing", EnableDistributedTracing(), "the engine's distributed-tracing correlation must stay off; the pinned hosting package is not validated with it"),
		new("correlation-settings", CorrelationSettings(), "the engine's correlation settings type is not used by this repository; the defaults stay"),
	];

	/// <summary>
	/// Scans the files that lie in the scanned folders and ignores the others.
	/// </summary>
	/// <param name="files">The parsed files.</param>
	/// <param name="scannedPaths">The scanned folders.</param>
	/// <returns>One finding per occurrence.</returns>
	public static IReadOnlyList<SourceViolation> Scan(IEnumerable<CSharpSourceFile> files, IReadOnlyList<string> scannedPaths)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(scannedPaths);

		return
		[
			.. files
				.Where(file => BannedApiRules.IsScanned(file.RelativePath, scannedPaths))
				.SelectMany(file => SourcePatternRules.Scan(file, Patterns, RULE)),
		];
	}

	/// <summary>
	/// Matches any mention of <c>EnableDistributedTracing</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bEnableDistributedTracing\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex EnableDistributedTracing();

	/// <summary>
	/// Matches any mention of <c>CorrelationSettings</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bCorrelationSettings\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex CorrelationSettings();
}
