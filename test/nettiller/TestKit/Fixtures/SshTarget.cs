// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// A real SSH server the T2 tests run against, with everything a client needs to trust and log in to it.
/// </summary>
/// <param name="Host">The host name or address to connect to (for a container: what Testcontainers reports, which may be <c>localhost</c>).</param>
/// <param name="Port">The SSH port.</param>
/// <param name="User">The login user.</param>
/// <param name="Password">The login password.</param>
/// <param name="Secret">The enable secret (or <c>sudo</c> password), or <see langword="null"/> when the target has none. <see cref="Apply"/> does not configure it: only the elevation tests do.</param>
/// <param name="DeviceType">The NetTiller device type of the target.</param>
/// <param name="HostKeyFingerprintSha256">The SHA-256 fingerprint of the server's host key, in the unpadded base64 form (43 characters, no prefix). Always pinned: the T2 tests never accept an unknown key.</param>
/// <param name="Source">Where the target comes from.</param>
/// <param name="WritesAllowed">Whether tests that change the target (upload and overwrite files, elevate, reconfigure) may run against it.</param>
/// <param name="Description">A short description for the test output.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Part of the public surface of the SSH target fixture that xunit injects into public test classes.")]
public sealed record SshTarget(
	string Host,
	int Port,
	string User,
	string Password,
	string? Secret,
	string DeviceType,
	string HostKeyFingerprintSha256,
	SshTargetSource Source,
	bool WritesAllowed,
	string Description)
{
	/// <summary>Gets the <c>host:port</c> key of the host-key pin.</summary>
	public string PinKey => string.Create(CultureInfo.InvariantCulture, $"{Host}:{Port}");

	/// <summary>Creates the NetTiller target that addresses the server.</summary>
	/// <returns>The target.</returns>
	public DeviceTarget ToDeviceTarget() => new(Host, Port, DeviceType);

	/// <summary>Applies the login and the device type of the server to client options (not the secret, which would elevate every session, and not the host-key pin, which is an option of the SSH package: see <see cref="ApplySsh"/>).</summary>
	/// <param name="options">The options to fill.</param>
	public void Apply(NetTillerOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		options.Username = User;
		options.Password = Password;
		options.DeviceType = DeviceType;
		options.ConnectionTimeout = TimeSpan.FromSeconds(20);
		options.ReadTimeout = TimeSpan.FromSeconds(20);
		options.SessionAcquireTimeout = TimeSpan.FromSeconds(30);
		options.SessionCloseTimeout = TimeSpan.FromSeconds(5);
	}

	/// <summary>Applies the Strict host-key pin of the server to the options of the SSH transport.</summary>
	/// <param name="options">The options to fill.</param>
	public void ApplySsh(SshOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		options.HostKeyVerification = SshHostKeyVerificationMode.Strict;
		options.HostKeyFingerprints[PinKey] = HostKeyFingerprintSha256;
	}
}
