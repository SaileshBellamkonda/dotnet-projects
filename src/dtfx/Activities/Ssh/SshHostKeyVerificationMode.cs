// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Specifies how an SSH connection verifies the host key presented by the remote server.
/// </summary>
/// <remarks>
/// The default, <see cref="Strict"/>, is the enum's zero value, so a configuration section that fails to bind
/// <see cref="SshOptions.HostKeyVerification"/> at all is also secure by default.
/// </remarks>
/// <seealso cref="SshOptions"/>
public enum SshHostKeyVerificationMode
{
	/// <summary>
	/// Refuse any host key that does not match a fingerprint configured in <see cref="SshOptions.HostKeyFingerprints"/>.
	/// </summary>
	Strict = 0,

	/// <summary>
	/// Accept any host key presented by the server, and log a warning for every connection. Intended for bootstrap
	/// and development use only; it disables protection against machine-in-the-middle attacks.
	/// </summary>
	AcceptAny = 1,
}
