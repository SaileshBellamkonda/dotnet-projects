// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Resume;

/// <summary>Tells the server that this client can resume.</summary>
/// <remarks>Specification: RFC 8308 sections 2.3 and 2.5.</remarks>
internal sealed class SshResumeAnnouncement : ISshExtension
{
	public string Name => SshResumeNames.EXTENSION;

	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => "1"u8.ToArray();

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshResumeAnnouncement;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshResumeAnnouncement).GetHashCode(StringComparison.Ordinal);
}
