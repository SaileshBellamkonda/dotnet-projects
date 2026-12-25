// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Internal;

/// <summary>The connections that the configuration defines.</summary>
internal sealed class ConfigurationConnectionSource : IConnectionSource
{
	/// <inheritdoc />
	public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken) => throw new NotImplementedException();
}
