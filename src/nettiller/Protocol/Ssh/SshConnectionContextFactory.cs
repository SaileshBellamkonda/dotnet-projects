// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Registry;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The login of one SSH endpoint: the device itself or its jump host.
/// </summary>
/// <param name="Username">The user name.</param>
/// <param name="Password">The password, or <see langword="null"/>.</param>
/// <param name="PrivateKey">The key text, or <see langword="null"/>.</param>
/// <param name="PrivateKeyPath">The key file path, or <see langword="null"/>.</param>
/// <param name="PrivateKeyPassphrase">The passphrase of the key, or <see langword="null"/>.</param>
internal sealed record SshCredentials(string? Username, string? Password, string? PrivateKey, string? PrivateKeyPath, string? PrivateKeyPassphrase)
{
	/// <inheritdoc/>
	public override string ToString() => "SshCredentials { redacted }";
}

/// <summary>
/// The settings of one SSH connection that come from the request and the options, resolved once.
/// </summary>
/// <param name="MaxChannels">The number of channels the connection may have open, the shell included.</param>
/// <param name="AllowKeyboardInteractive">Whether keyboard-interactive authentication may follow the password.</param>
/// <param name="Verification">How the host key is verified.</param>
/// <param name="Fingerprints">The trusted fingerprints.</param>
/// <param name="ConfigureIdentity">The hook that adjusts the connection identity, or <see langword="null"/>.</param>
/// <param name="Logger">The logger.</param>
internal sealed record SshConnectionSettings(
	int MaxChannels,
	bool AllowKeyboardInteractive,
	SshHostKeyVerificationMode Verification,
	IReadOnlyDictionary<string, string> Fingerprints,
	Func<SshConnectionIdentity, SshConnectionIdentity>? ConfigureIdentity,
	ILogger Logger);

/// <summary>
/// Builds the connection identity of one endpoint: the authentication chain and the host key check.
/// </summary>
/// <remarks>
/// The authentication chain is the private key (inline text, then file), then the password, then keyboard-interactive (only when a password exists and the options allow it). Every key that was loaded
/// is disposed when building fails, and a key that cannot be loaded is reported without the parser's message, which can contain key bytes.
/// </remarks>
internal static class SshConnectionContextFactory
{
	/// <summary>Builds the context of one endpoint.</summary>
	/// <param name="host">The host to connect to, and the host key is verified for.</param>
	/// <param name="port">The port.</param>
	/// <param name="credentials">The login.</param>
	/// <param name="settings">The settings of the connection.</param>
	/// <param name="registry">The key types of the client.</param>
	/// <returns>A context the caller disposes.</returns>
	/// <exception cref="DeviceAuthenticationException">No authentication method is configured or a private key cannot be loaded.</exception>
	/// <exception cref="InvalidOperationException">The identity hook of <see cref="SshConnectionSettings.ConfigureIdentity"/> returned no identity.</exception>
	internal static SshConnectionContext Create(string host, int port, SshCredentials credentials, SshConnectionSettings settings, ISshRegistry registry)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(host);
		ArgumentNullException.ThrowIfNull(credentials);
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(registry);

		if (string.IsNullOrWhiteSpace(credentials.Username))
		{
			throw new DeviceAuthenticationException("The user name is not configured.");
		}

		List<IDisposable> disposables = [];
		try
		{
			List<ISshClientAuthenticationMethod> methods = BuildAuthenticationMethods(credentials, settings.AllowKeyboardInteractive, registry, disposables);
			if (methods.Count == 0)
			{
				throw new DeviceAuthenticationException("Authentication is not configured. Provide a private key, a private key path, or a password.");
			}

			return new SshConnectionContext(host, port, credentials.Username, methods, settings, disposables);
		}
		catch
		{
			foreach (IDisposable disposable in disposables)
			{
				disposable.Dispose();
			}

			throw;
		}
	}

	private static List<ISshClientAuthenticationMethod> BuildAuthenticationMethods(SshCredentials credentials, bool allowKeyboardInteractive, ISshRegistry registry, List<IDisposable> disposables)
	{
		List<ISshClientAuthenticationMethod> methods = [];
		List<ISshSigner> keys = [];

		if (!string.IsNullOrEmpty(credentials.PrivateKey))
		{
			keys.Add(Keep(SshPrivateKeyLoader.Load(credentials.PrivateKey, credentials.PrivateKeyPassphrase, registry), disposables));
		}

		if (!string.IsNullOrEmpty(credentials.PrivateKeyPath))
		{
			keys.Add(Keep(SshPrivateKeyLoader.Load(ReadKeyFile(credentials.PrivateKeyPath), credentials.PrivateKeyPassphrase, registry), disposables));
		}

		if (keys.Count > 0)
		{
			methods.Add(new SshPublicKeyAuthenticationMethod(keys));
		}

		if (!string.IsNullOrEmpty(credentials.Password))
		{
			methods.Add(new SshPasswordAuthenticationMethod(new ConfiguredPassword(credentials.Password)));

			if (allowKeyboardInteractive)
			{
				// Only the first prompt of the exchange is the password's to answer; a password change or a one-time code is never typed with it (see the responder).
				methods.Add(new SshKeyboardInteractiveAuthenticationMethod(new SshKeyboardInteractiveResponder(credentials.Password)));
			}
		}

		return methods;
	}

	private static ISshPrivateKey Keep(ISshPrivateKey key, List<IDisposable> disposables)
	{
		disposables.Add(key);
		return key;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "A key file can be unreadable for many reasons; all are reported uniformly.")]
	private static string ReadKeyFile(string path)
	{
		try
		{
			return File.ReadAllText(path);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			throw new DeviceAuthenticationException("Failed to load the configured private key. Verify the private key, its path, and its passphrase.", SshExceptionSanitizer.Sanitize(ex));
		}
	}

	// The password of the configuration. A new password is never offered: a probe or a command must not change the password of an account.
	private sealed class ConfiguredPassword(string password) : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(password.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}
}
