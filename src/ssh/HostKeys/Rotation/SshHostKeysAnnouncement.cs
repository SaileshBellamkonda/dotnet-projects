// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.HostKeys.Rotation;

// Says in SSH_MSG_EXT_INFO that this end knows the standard request names.
// Specification: draft-ietf-sshm-hostkey-update-02 section 2.4.
internal sealed class SshHostKeysAnnouncement : ISshExtension
{
	public string Name => SshRotationNames.EXTENSION;

	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => "0"u8.ToArray();

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshHostKeysAnnouncement;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshHostKeysAnnouncement).GetHashCode(StringComparison.Ordinal);
}
