// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Patch;

/// <summary>
/// The limits of parsing, applying and computing a JSON Patch.
/// </summary>
/// <remarks>
/// <para>
/// Input that exceeds a limit fails with a <see cref="JsonPatchException"/>. A value below one is rejected, with an
/// <see cref="ArgumentOutOfRangeException"/>, by the method that is given the options.
/// </para>
/// </remarks>
public sealed record JsonPatchOptions
{
	/// <summary>
	/// Gets the most operations a patch may have.
	/// </summary>
	/// <value>The number of operations; the default is 10,000.</value>
	public int MaxOperations { get; init; } = 10_000;

	/// <summary>
	/// Gets the deepest nesting one document, or the value of one operation, may have.
	/// </summary>
	/// <value>The number of levels of arrays and objects; the default is 64.</value>
	/// <remarks>
	/// <para>The array of a patch and the object of an operation around a value do not count.</para>
	/// </remarks>
	public int MaxDocumentDepth { get; init; } = 64;

	/// <summary>
	/// Gets the most work one application or comparison of documents may do.
	/// </summary>
	/// <value>The number of nodes copied, compared or moved; the default is 1,000,000.</value>
	public int MaxWork { get; init; } = 1_000_000;

	/// <summary>
	/// Returns the given options, or the defaults, after checking every limit.
	/// </summary>
	internal static JsonPatchOptions Checked(JsonPatchOptions? options)
	{
		JsonPatchOptions limits = options ?? new();
		ArgumentOutOfRangeException.ThrowIfLessThan(limits.MaxOperations, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(limits.MaxDocumentDepth, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(limits.MaxWork, 1, nameof(options));
		return limits;
	}
}
