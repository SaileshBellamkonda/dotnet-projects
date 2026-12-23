// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// The limits and the log delegate of a <see cref="JsonLogicEngine"/>.
/// </summary>
/// <remarks>
/// <para>
/// A rule or an evaluation that exceeds a limit fails with a <see cref="JsonLogicException"/>. The engine constructor rejects
/// a limit below one.
/// </para>
/// </remarks>
public sealed record JsonLogicEngineOptions
{
	/// <summary>
	/// Gets the deepest nesting a rule may have.
	/// </summary>
	/// <value>The number of nested JSON levels; the default is 64.</value>
	public int MaxDepth { get; init; } = 64;

	/// <summary>
	/// Gets the most nodes a rule may have.
	/// </summary>
	/// <value>The number of nodes; the default is 10,000.</value>
	public int MaxNodes { get; init; } = 10_000;

	/// <summary>
	/// Gets the most work one evaluation may do.
	/// </summary>
	/// <value>The number of work units; the default is 1,000,000.</value>
	public int MaxWork { get; init; } = 1_000_000;

	/// <summary>
	/// Gets a value indicating whether the engine also knows the extension operators, which jsonlogic.com does not define.
	/// </summary>
	/// <value>
	/// <see langword="false"/> (the default) for the jsonlogic.com operators; <see langword="true"/> to add the extension
	/// operators, whose names a custom operator then cannot use.
	/// </value>
	public bool EnableExtensions { get; init; }

	/// <summary>
	/// Gets the delegate the <c>log</c> operator writes to.
	/// </summary>
	/// <value>The delegate, or <see langword="null"/> (the default) to write nothing.</value>
	public Action<JsonNode?>? Log { get; init; }
}
