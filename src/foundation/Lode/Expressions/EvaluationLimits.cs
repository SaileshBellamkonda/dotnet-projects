// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// What one operation may spend, with everything it imports.
/// </summary>
/// <param name="limits">The limits.</param>
/// <param name="maxSteps">The steps of the operation, when they are not those of <see cref="LodeLimits.MaxExpressionSteps"/>.</param>
/// <param name="stepCode">The code of too many steps.</param>
/// <remarks>
/// <para>
/// Each budget is charged before what it bounds is made or done. A method that returns <see langword="false"/> has found the
/// limit breached; the caller reports it.
/// </para>
/// </remarks>
internal sealed class EvaluationLimits(LodeLimits limits, long? maxSteps = null, string stepCode = DiagnosticCodes.GBLD0016)
{
	private long _nodes;
	private long _steps;
	private long _computedBytes;
	private long _totalBytes;
	private int _imports;

	/// <summary>Gets the limits.</summary>
	/// <value>Those of the operation.</value>
	public LodeLimits Limits { get; } = limits;

	/// <summary>Gets the most steps of the operation.</summary>
	/// <value>The limit that <see cref="TryCountSteps"/> checks.</value>
	public long MaxSteps { get; } = maxSteps ?? limits.MaxExpressionSteps;

	/// <summary>Gets the code of too many steps.</summary>
	/// <value>A constant of <see cref="DiagnosticCodes"/>.</value>
	public string StepCode { get; } = stepCode;

	/// <summary>Gets the most bytes of one imported document.</summary>
	/// <value><see langword="null"/> without a limit of its own.</value>
	public int? MaxImportBytes { get; init; }

	/// <summary>Gets or sets the time left for resolvers.</summary>
	/// <value>Starts at <see cref="LodeLimits.ResolveTimeout"/>.</value>
	public TimeSpan ResolveTime { get; set; } = limits.ResolveTimeout;

	/// <summary>Gets or sets the time left for host functions.</summary>
	/// <value>Starts at <see cref="LodeLimits.HostTimeout"/>.</value>
	public TimeSpan HostTime { get; set; } = limits.HostTimeout;

	/// <summary>Counts values.</summary>
	/// <param name="count">The number of values.</param>
	/// <returns><see langword="false"/> above <see cref="LodeLimits.MaxNodes"/>.</returns>
	public bool TryCountNodes(long count)
		=> (_nodes = Sum(_nodes, count)) <= Limits.MaxNodes;

	/// <summary>Gets the number of values that can still be made.</summary>
	/// <value>0 once <see cref="LodeLimits.MaxNodes"/> is reached.</value>
	public int RemainingNodes => (int)Math.Max(0, Limits.MaxNodes - _nodes);

	/// <summary>Counts evaluation work.</summary>
	/// <param name="steps">The steps.</param>
	/// <returns><see langword="false"/> above <see cref="MaxSteps"/>.</returns>
	public bool TryCountSteps(long steps)
		=> (_steps = Sum(_steps, steps)) <= MaxSteps;

	/// <summary>Counts the bytes of a string that evaluation creates.</summary>
	/// <param name="bytes">The UTF-8 length.</param>
	/// <returns><see langword="false"/> above <see cref="LodeLimits.MaxComputedBytes"/>.</returns>
	public bool TryCountComputedBytes(long bytes)
		=> (_computedBytes = Sum(_computedBytes, bytes)) <= Limits.MaxComputedBytes;

	/// <summary>Counts the bytes of an input.</summary>
	/// <param name="bytes">The length.</param>
	/// <returns><see langword="false"/> above <see cref="LodeLimits.MaxTotalBytes"/>.</returns>
	public bool TryCountInputBytes(long bytes)
		=> (_totalBytes = Sum(_totalBytes, bytes)) <= Limits.MaxTotalBytes;

	/// <summary>Gets the most bytes that the next imported document may have.</summary>
	/// <value>The least of the limit of a document, that of an import and what is left of the total.</value>
	public int NextImportBytes
		=> (int)Math.Max(0, Math.Min(Math.Min(Limits.MaxDocumentBytes, MaxImportBytes ?? int.MaxValue), Limits.MaxTotalBytes - _totalBytes));

	/// <summary>Counts an imported document.</summary>
	/// <returns><see langword="false"/> above <see cref="LodeLimits.MaxImports"/>.</returns>
	public bool TryCountImport()
		=> ++_imports <= Limits.MaxImports;

	private static long Sum(long total, long more)
		=> more > long.MaxValue - total ? long.MaxValue : total + more;
}
