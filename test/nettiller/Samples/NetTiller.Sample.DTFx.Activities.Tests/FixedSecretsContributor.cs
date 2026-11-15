// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample.DTFx.Activities;

/// <summary>
/// An <see cref="ISecretsContributor"/> of a test protocol that supplies the values it was given, as the contributor of a protocol with a jump host does.
/// </summary>
/// <param name="secrets">The values that <see cref="GetSecrets"/> supplies.</param>
internal sealed class FixedSecretsContributor(params IEnumerable<string?> secrets) : ISecretsContributor
{
	private readonly string?[] _secrets = [.. secrets];

	/// <inheritdoc/>
	public IEnumerable<string?> GetSecrets() => _secrets;
}
