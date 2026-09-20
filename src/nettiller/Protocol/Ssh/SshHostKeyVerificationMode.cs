// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// How the SSH host key a device presents is verified.
/// </summary>
/// <remarks>
/// <para>
/// A device is authenticated to the client by its host key. <see cref="Strict"/> accepts only a key whose SHA-256 fingerprint is pinned in
/// <see cref="SshOptions.HostKeyFingerprints"/>; <see cref="AcceptAny"/> accepts whatever key is presented and exists to discover a fingerprint on a first connection in a
/// non-production configuration.
/// </para>
/// </remarks>
public enum SshHostKeyVerificationMode
{
	/// <summary>Only a host key with a pinned fingerprint is accepted; a device without a pin is refused before any socket is opened.</summary>
	Strict = 0,

	/// <summary>Any host key is accepted without verification (a warning is logged with the fingerprint). Never use it in production.</summary>
	AcceptAny = 1,
}
