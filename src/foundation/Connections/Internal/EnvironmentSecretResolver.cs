// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Internal;

/// <summary>Resolves <c>secret:env:{variable}</c>.</summary>
internal sealed class EnvironmentSecretResolver : ISecretResolver
{
	/// <inheritdoc />
	public string Scheme => "env";

	/// <inheritdoc />
	public ValueTask<string?> ResolveAsync(string reference, CancellationToken cancellationToken) =>
		ValueTask.FromResult(Environment.GetEnvironmentVariable(reference));
}
