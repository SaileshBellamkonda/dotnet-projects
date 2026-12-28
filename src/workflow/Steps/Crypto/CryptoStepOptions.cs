// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>The keys and the limit of the Crypto steps.</summary>
public sealed class CryptoStepOptions
{
	/// <summary>Gets the keys by the name a request gives. A name has 1 to 64 ASCII letters, digits, <c>.</c>, <c>_</c> or <c>-</c>.</summary>
	/// <value>The keys; names are compared with case. Empty by default.</value>
	public IDictionary<string, CryptoKeyOptions> Keys { get; } = new Dictionary<string, CryptoKeyOptions>(StringComparer.Ordinal);

	/// <summary>Gets or sets the most bytes a step takes as data.</summary>
	/// <value>The limit in bytes; 1,048,576 by default.</value>
	public int MaxInputBytes { get; set; } = 1_048_576;
}
