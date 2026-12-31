// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Lode.Expressions.Testing;

/// <summary>
/// A resolver that holds its documents and its allow-list, and records what it loads.
/// </summary>
internal sealed class FakeImportResolver : ILodeImportResolver
{
	/// <summary>Gets the allowed references and their documents; null for one that has no document.</summary>
	/// <value>Empty at first, which allows nothing.</value>
	public Dictionary<string, string?> Documents { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the references that were loaded.</summary>
	/// <value>In the order of the calls.</value>
	public List<string> Loads { get; } = [];

	/// <summary>Gets the most bytes of each load.</summary>
	/// <value>In the order of <see cref="Loads"/>.</value>
	public List<int> MaxBytes { get; } = [];

	/// <summary>Gets a value indicating whether the resolver waits until its token is cancelled.</summary>
	/// <value>Off by default.</value>
	public bool Waits { get; init; }

	/// <summary>Gets a value indicating whether the token of a waiting call was cancelled.</summary>
	/// <value>Set by the call.</value>
	public bool Cancelled { get; private set; }

	/// <inheritdoc/>
	public async ValueTask<LodeImportResult> ResolveAsync(string reference, string? importingSource, int maxBytes, CancellationToken cancellationToken = default)
	{
		if (!Documents.TryGetValue(reference, out string? document))
		{
			return LodeImportResult.Blocked;
		}

		Loads.Add(reference);
		MaxBytes.Add(maxBytes);
		if (Waits)
		{
			try
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				Cancelled = true;
				throw;
			}
		}

		return document is null ? LodeImportResult.NotFound : LodeImportResult.Loaded(Encoding.UTF8.GetBytes(document), reference);
	}
}
