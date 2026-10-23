// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The thin adapter between the Docker-tier tests of this project (which need Core internals and therefore live here) and the shared SSH target fixture.
/// </summary>
/// <remarks>
/// <para>
/// Where the SSH server comes from is decided by <see cref="SshTargetFixture"/>, which <c>NetTiller.TestKit</c> provides: the bring-your-own host of
/// <c>NETTILLER_IT_HOST</c> (with <c>NETTILLER_IT_HOST_KEY</c>, <c>NETTILLER_IT_USER</c> and <c>NETTILLER_IT_PASSWORD</c>), else a throwaway <c>linuxserver/openssh-server</c> container from
/// Testcontainers, else a skip with the reason. This class only turns the <see cref="SshTarget"/> it resolves into client options and adds the few things the tests here need
/// on top: options for the internals-level tests, the host-key pin for the bare host name, and the address a container reaches itself at.
/// </para>
/// </remarks>
internal static class IntegrationEnvironment
{
	/// <summary>The address of the container's own <c>sshd</c> as seen from inside the container, which is where the jump host tests connect through the bastion.</summary>
	public const string JUMP_TARGET_HOST = "127.0.0.1";

	/// <summary>The port of the container's own <c>sshd</c> as seen from inside the container.</summary>
	public const int JUMP_TARGET_PORT = 2222;

	/// <summary>Gets the <c>host:port</c> pin key of the jump target.</summary>
	public static string JumpTargetKey => string.Create(CultureInfo.InvariantCulture, $"{JUMP_TARGET_HOST}:{JUMP_TARGET_PORT}");

	/// <summary>Gets the NetTiller target of the container's own <c>sshd</c> as seen through a bastion.</summary>
	public static DeviceTarget JumpTarget => new(JUMP_TARGET_HOST, JUMP_TARGET_PORT, "linux");

	/// <summary>
	/// Builds the options of a client that talks to a server: its login, the Strict host-key pin, generous timeouts, and then the test's own changes.
	/// </summary>
	/// <param name="target">The server.</param>
	/// <param name="configure">The test's changes, applied last.</param>
	/// <returns>The options.</returns>
	public static NetTillerOptions Options(SshTarget target, Action<NetTillerOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(target);

		NetTillerOptions options = new();
		target.Apply(options);
		configure?.Invoke(options);
		return options;
	}

	/// <summary>
	/// Builds a service provider with NetTiller and its SSH transport registered for a server, the way a consumer registers them.
	/// </summary>
	/// <param name="target">The server.</param>
	/// <param name="configure">The test's option changes, applied after the server's login.</param>
	/// <param name="configureSsh">The test's changes to the SSH options, applied after the server's Strict host-key pin.</param>
	/// <returns>The provider; the caller disposes it.</returns>
	public static ServiceProvider CreateProvider(SshTarget target, Action<NetTillerOptions>? configure = null, Action<SshOptions>? configureSsh = null)
	{
		ArgumentNullException.ThrowIfNull(target);

		ServiceCollection services = new();
		services
			.AddNetTillerWithDefaultDrivers(options =>
			{
				target.Apply(options);
				configure?.Invoke(options);
			})
			.UseSshProtocol(ssh =>
			{
				target.ApplySsh(ssh);
				configureSsh?.Invoke(ssh);
			});
		return services.BuildServiceProvider();
	}

	/// <summary>
	/// Replaces the pins of the SSH options with one pin for the bare host name: it covers the fallback lookup of a pin
	/// by host and, together with a <c>SHA256:</c> prefix or padding, every accepted spelling of a fingerprint. The <c>host:port</c> pin the fixture applied would otherwise win over it.
	/// </summary>
	/// <param name="options">The SSH options to change.</param>
	/// <param name="target">The server whose host name is pinned.</param>
	/// <param name="fingerprint">The fingerprint to pin, in any accepted spelling.</param>
	public static void PinHost(SshOptions options, SshTarget target, string fingerprint)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(fingerprint);

		options.HostKeyFingerprints.Clear();
		options.HostKeyFingerprints[target.Host] = fingerprint;
	}

	/// <summary>
	/// Configures a jump host: the server itself is the bastion (logged in with its own credentials) and the device is the same server again, at <see cref="JumpTarget"/> from the inside.
	/// Both hops are pinned by <c>host:port</c> with the server's fingerprint, the bastion by <see cref="SshTarget.PinKey"/>.
	/// </summary>
	/// <param name="options">The SSH options to change.</param>
	/// <param name="target">The server that is the bastion.</param>
	public static void UseJumpHost(SshOptions options, SshTarget target)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(target);

		options.JumpHost = new SshJumpHostOptions { Host = target.Host, Port = target.Port, Username = target.User, Password = target.Password };
		options.HostKeyFingerprints[target.PinKey] = target.HostKeyFingerprintSha256;
		options.HostKeyFingerprints[JumpTargetKey] = target.HostKeyFingerprintSha256;
	}
}
