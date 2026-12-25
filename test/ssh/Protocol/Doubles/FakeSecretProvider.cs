// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A secret provider as a consumer would supply one; it has no secret.</summary>
internal sealed class FakeSecretProvider : ISshSecretProvider
{
	public ValueTask<char[]?> GetSecretAsync(SshSecretRequest request, CancellationToken cancellationToken = default) => ValueTask.FromResult<char[]?>(null);
}
