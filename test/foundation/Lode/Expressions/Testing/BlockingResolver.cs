// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Expressions.Testing;

/// <summary>
/// A resolver that blocks the calling thread until it is released, whatever its token says.
/// </summary>
/// <param name="release">What releases it.</param>
internal sealed class BlockingResolver(ManualResetEventSlim release) : ILodeImportResolver
{
	/// <inheritdoc/>
	public ValueTask<LodeImportResult> ResolveAsync(string reference, string? importingSource, int maxBytes, CancellationToken cancellationToken = default)
	{
		release.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
		return ValueTask.FromResult(LodeImportResult.NotFound);
	}
}
