// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Connections.Internal;

/// <summary>Resolves <c>secret:config:{key}</c>, which reaches every vault that is a configuration provider.</summary>
/// <param name="configuration">The configuration to read.</param>
internal sealed class ConfigurationSecretResolver(IConfiguration configuration) : ISecretResolver
{
	/// <inheritdoc />
	public string Scheme => "config";

	/// <inheritdoc />
	public ValueTask<string?> ResolveAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult(configuration[reference]);
}
