// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// The shape of the API keys the store issues: <c>wfk_</c>, a public id of 12 characters, <c>_</c> and a secret of 43
/// base64url characters.
/// </summary>
internal static partial class ApiKeyFormat
{
	/// <summary>The length of a raw key.</summary>
	internal const int LENGTH = 60;

	/// <summary>The length of the lookup prefix, <c>wfk_</c> and the public id: the only part of a raw key that is stored.</summary>
	internal const int PREFIX_LENGTH = 16;

	/// <summary>Tells whether a presented key has the shape of an issued one.</summary>
	/// <param name="key">The presented key.</param>
	/// <returns><see langword="true"/> when the whole of <paramref name="key"/> has that shape.</returns>
	internal static bool IsWellFormed(string key) => key.Length == LENGTH && Pattern().IsMatch(key);

	// \A and \z, not ^ and $: $ also matches before a final line feed. No match timeout: the length is checked first and
	// nothing backtracks, and a timeout's exception would carry the key as its input.
	[GeneratedRegex(@"\Awfk_[a-z0-9]{12}_[A-Za-z0-9_-]{43}\z", RegexOptions.CultureInvariant)]
	private static partial Regex Pattern();
}
