// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Supplies the secrets that the SSH options of a credential domain hold and that Core does not know: the password, the private key and the key passphrase of the jump host.
/// </summary>
/// <remarks>
/// <para>
/// A layer above Core that returns text to a caller (the workflow steps, the Durable Task activities) removes the secrets of the Core options from it, and asks the contributors of the credential domain for the rest. An error of
/// the SSH transport that names the jump host can carry text the hop printed, so the three secrets of the hop belong to that set. The user name, the host and the path of a key file are not secrets of the hop and are not supplied.
/// </para>
/// <para>
/// The values are read from the options when <see cref="GetSecrets"/> is called and are not kept, so options that change while the host runs are followed. The value of a private key is supplied whole, as one string.
/// </para>
/// </remarks>
/// <param name="options">Reads the SSH options of the credential domain that the contributor was registered for.</param>
internal sealed class SshSecretsContributor(Func<SshOptions> options) : ISecretsContributor
{
	/// <inheritdoc/>
	public IEnumerable<string?> GetSecrets()
	{
		SshJumpHostOptions? jumpHost = options().JumpHost;
		return [jumpHost?.Password, jumpHost?.PrivateKey, jumpHost?.PrivateKeyPassphrase];
	}
}
