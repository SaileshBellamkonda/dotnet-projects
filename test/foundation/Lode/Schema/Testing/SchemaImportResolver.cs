// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Lode.Expressions;

namespace GoldBull.Lode.Schema.Testing;

/// <summary>
/// A resolver that holds its documents.
/// </summary>
/// <param name="documents">Each reference with its document.</param>
internal sealed class SchemaImportResolver(params (string Reference, string Document)[] documents) : ILodeImportResolver
{
	/// <summary>Gets the references that were asked for.</summary>
	/// <value>In order.</value>
	public List<string> Asked { get; } = [];

	/// <summary>Gets the most bytes of each call.</summary>
	/// <value>In order.</value>
	public List<int> MaxBytes { get; } = [];

	/// <inheritdoc/>
	public ValueTask<LodeImportResult> ResolveAsync(string reference, string? importingSource, int maxBytes, CancellationToken cancellationToken = default)
	{
		Asked.Add(reference);
		MaxBytes.Add(maxBytes);
		foreach ((string name, string document) in documents)
		{
			if (string.Equals(name, reference, StringComparison.Ordinal))
			{
				return ValueTask.FromResult(LodeImportResult.Loaded(Encoding.UTF8.GetBytes(document), reference));
			}
		}

		return ValueTask.FromResult(LodeImportResult.Blocked);
	}
}
