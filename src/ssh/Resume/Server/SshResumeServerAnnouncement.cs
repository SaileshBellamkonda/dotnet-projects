// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Resume.Server;

/// <summary>Tells the client that this server can resume.</summary>
/// <remarks>Specification: RFC 8308 sections 2.3 and 2.5.</remarks>
internal sealed class SshResumeServerAnnouncement : ISshExtension
{
	public string Name => SshResumeNames.EXTENSION;

	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => "1"u8.ToArray();

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshResumeServerAnnouncement;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshResumeServerAnnouncement).GetHashCode(StringComparison.Ordinal);
}
