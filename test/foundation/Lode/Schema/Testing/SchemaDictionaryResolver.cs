// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Lode.Schema.Testing;

/// <summary>
/// A schema resolver that holds its schemas and blocks every other reference.
/// </summary>
/// <param name="schemas">Each reference with its schema.</param>
internal sealed class SchemaDictionaryResolver(params (string Reference, string Schema)[] schemas) : ILodeSchemaResolver
{
	/// <summary>Gets the references that were asked for.</summary>
	/// <value>In order.</value>
	public List<string> Asked { get; } = [];

	/// <inheritdoc/>
	public ValueTask<LodeSchemaResolveResult> ResolveAsync(string reference, string? documentSource, int maxBytes, CancellationToken cancellationToken = default)
	{
		Asked.Add(reference);
		foreach ((string name, string schema) in schemas)
		{
			if (string.Equals(name, reference, StringComparison.Ordinal))
			{
				return ValueTask.FromResult(LodeSchemaResolveResult.Loaded(Encoding.UTF8.GetBytes(schema), "/private/store/" + name));
			}
		}

		return ValueTask.FromResult(LodeSchemaResolveResult.Blocked);
	}
}
