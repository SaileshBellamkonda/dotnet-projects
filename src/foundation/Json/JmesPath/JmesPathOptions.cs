// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>
/// The limits of a <see cref="JmesPathEngine"/>.
/// </summary>
/// <remarks>
/// <para>
/// An expression or an evaluation that exceeds a limit fails with a <see cref="JmesPathException"/> of type
/// <see cref="JmesPathErrorType.LimitExceeded"/>.
/// </para>
/// </remarks>
public sealed record JmesPathOptions
{
	/// <summary>
	/// Gets the longest expression accepted.
	/// </summary>
	/// <value>The number of characters; the default is 8,192.</value>
	public int MaxExpressionLength { get; init; } = 8_192;

	/// <summary>
	/// Gets the deepest nesting an expression may have, when it is parsed and when it runs.
	/// </summary>
	/// <value>The number of levels; the default is 64.</value>
	public int MaxDepth { get; init; } = 64;

	/// <summary>
	/// Gets the deepest nesting a document may have.
	/// </summary>
	/// <value>The number of levels; the default is 64.</value>
	public int MaxDocumentDepth { get; init; } = 64;

	/// <summary>
	/// Gets the most work one evaluation may do.
	/// </summary>
	/// <value>The number of work units; the default is 1,000,000.</value>
	public int MaxWork { get; init; } = 1_000_000;

	/// <summary>
	/// Gets the most parsed expressions an engine keeps for reuse.
	/// </summary>
	/// <value>The number of expressions; the default is 256.</value>
	/// <remarks>
	/// <para>The least recently used expression is evicted when there is no room for another one.</para>
	/// </remarks>
	public int MaxCachedExpressions { get; init; } = 256;
}
