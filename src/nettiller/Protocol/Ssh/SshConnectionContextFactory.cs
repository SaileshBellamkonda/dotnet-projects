// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

using Renci.SshNet;
using Renci.SshNet.Messages.Connection;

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
/// <param name="ConnectionTimeout">The longest time to connect and authenticate.</param>
/// <param name="Encoding">The text encoding of the connection.</param>
/// <param name="MaxChannels">The number of channels the connection may have open, the shell included.</param>
/// <param name="AllowKeyboardInteractive">Whether keyboard-interactive authentication may follow the password.</param>
/// <param name="Verification">How the host key is verified.</param>
/// <param name="Fingerprints">The trusted fingerprints.</param>
/// <param name="Configure">The hook that adjusts the connection information last, or <see langword="null"/>.</param>
/// <param name="AnswerServerProbes"><see langword="true"/> to answer the keep-alive probes a server sends on the shell channel (the default); <see langword="false"/> keeps the library's behaviour for tests that prove why the default exists.</param>
/// <param name="Logger">The logger.</param>
internal sealed record SshConnectionSettings(
	TimeSpan ConnectionTimeout,
	Encoding Encoding,
	int MaxChannels,
	bool AllowKeyboardInteractive,
	SshHostKeyVerificationMode Verification,
	IReadOnlyDictionary<string, string> Fingerprints,
	Action<ConnectionInfo>? Configure,
	bool AnswerServerProbes,
	ILogger Logger);

/// <summary>
/// Builds the connection information of the SSH library for one endpoint: the authentication chain, the timeouts, the channel budget and the answers to server probes.
/// </summary>
/// <remarks>
/// <para>
/// The authentication chain is the private key (inline text, then file), then the password, then keyboard-interactive (only when a password exists and the options allow it). Every partially
/// built authentication object is disposed when building fails, and a key that cannot be parsed is reported without the parser's message, which can contain key bytes.
/// </para>
/// <para>
/// <b>Server probes.</b> A server that wants to know whether the client is alive (<c>ClientAliveInterval</c> of OpenSSH) sends a <c>keepalive@openssh.com</c> request on the open channel and
/// counts the unanswered ones. The SSH library treats that request name as one it knows, so on the shell channel nobody replies and the server cuts a session that is silent for
/// <c>ClientAliveInterval</c> times <c>ClientAliveCountMax + 1</c>. Removing the name from <see cref="ConnectionInfo.ChannelRequests"/> makes the library answer it with a channel failure like it
/// answers any request it does not know, which a server counts as proof of life. This is verified against OpenSSH 10.3 and is not influenced by the client keep-alive interval.
/// </para>
/// </remarks>
internal static class SshConnectionContextFactory
{
	/// <summary>Builds the context of one endpoint.</summary>
	/// <param name="logicalHost">The host the host key is verified for.</param>
	/// <param name="logicalPort">The port the host key is verified for.</param>
	/// <param name="connectHost">The address to connect to; the local address of the forwarded port when a jump host is used.</param>
	/// <param name="connectPort">The port to connect to.</param>
	/// <param name="credentials">The login.</param>
	/// <param name="settings">The settings of the connection.</param>
	/// <returns>A context the caller disposes.</returns>
	/// <exception cref="DeviceAuthenticationException">No authentication method is configured or a private key cannot be loaded.</exception>
	internal static SshConnectionContext Create(
		string logicalHost,
		int logicalPort,
		string connectHost,
		int connectPort,
		SshCredentials credentials,
		SshConnectionSettings settings)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(logicalHost);
		ArgumentException.ThrowIfNullOrWhiteSpace(connectHost);
		ArgumentNullException.ThrowIfNull(credentials);
		ArgumentNullException.ThrowIfNull(settings);

		if (string.IsNullOrWhiteSpace(credentials.Username))
		{
			throw new DeviceAuthenticationException("The user name is not configured.");
		}

		List<IDisposable> disposables = [];
		try
		{
			List<AuthenticationMethod> methods = BuildAuthenticationMethods(credentials, credentials.Username, settings.AllowKeyboardInteractive, disposables);
			if (methods.Count == 0)
			{
				throw new DeviceAuthenticationException("Authentication is not configured. Provide a private key, a private key path, or a password.");
			}

			ConnectionInfo connectionInfo = new(connectHost, connectPort, credentials.Username, [.. methods])
			{
				Timeout = settings.ConnectionTimeout,
				Encoding = settings.Encoding,
				MaxSessions = settings.MaxChannels,

				// A refused channel is reported at once: the library would otherwise repeat the request ten times against a server that has no session left.
				RetryAttempts = 1,
			};

			if (settings.AnswerServerProbes)
			{
				_ = connectionInfo.ChannelRequests.Remove(KeepAliveRequestInfo.Name);
			}

			settings.Configure?.Invoke(connectionInfo);

			return new SshConnectionContext(connectionInfo, logicalHost, logicalPort, settings.Verification, settings.Fingerprints, disposables, settings.Logger);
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

	private static List<AuthenticationMethod> BuildAuthenticationMethods(SshCredentials credentials, string username, bool allowKeyboardInteractive, List<IDisposable> disposables)
	{
		List<AuthenticationMethod> methods = [];
		List<IPrivateKeySource> keySources = [];

		if (!string.IsNullOrEmpty(credentials.PrivateKey))
		{
			string keyText = credentials.PrivateKey;
			keySources.Add(LoadPrivateKey(() => new MemoryStream(Encoding.UTF8.GetBytes(keyText)), credentials.PrivateKeyPassphrase, disposables));
		}

		if (!string.IsNullOrEmpty(credentials.PrivateKeyPath))
		{
			string keyPath = credentials.PrivateKeyPath;
			keySources.Add(LoadPrivateKey(() => File.OpenRead(keyPath), credentials.PrivateKeyPassphrase, disposables));
		}

		if (keySources.Count > 0)
		{
			PrivateKeyAuthenticationMethod keyAuthentication = new(username, [.. keySources]);
			disposables.Add(keyAuthentication);
			methods.Add(keyAuthentication);
		}

		if (!string.IsNullOrEmpty(credentials.Password))
		{
			PasswordAuthenticationMethod passwordAuthentication = new(username, credentials.Password);
			disposables.Add(passwordAuthentication);
			methods.Add(passwordAuthentication);

			if (allowKeyboardInteractive)
			{
				// Only the first prompt of the exchange is the password's to answer; a password change or a one-time code is never typed with it (see the responder).
				KeyboardInteractiveAuthenticationMethod keyboardInteractive = new(username);
				SshKeyboardInteractiveResponder responder = new(credentials.Password);
				keyboardInteractive.AuthenticationPrompt += (_, e) => responder.Respond(e.Prompts);
				disposables.Add(keyboardInteractive);
				methods.Add(keyboardInteractive);
			}
		}

		return methods;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "A configured private key can fail to load for many library- and format-specific reasons; all are reported uniformly without echoing the parser message, which can include key bytes.")]
	private static PrivateKeyFile LoadPrivateKey(Func<Stream> openStream, string? passphrase, List<IDisposable> disposables)
	{
		try
		{
			using Stream stream = openStream();
			PrivateKeyFile privateKeyFile = string.IsNullOrEmpty(passphrase)
				? new PrivateKeyFile(stream)
				: new PrivateKeyFile(stream, passphrase);
			disposables.Add(privateKeyFile);
			return privateKeyFile;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// Deliberately neither ex.Message nor ex: key-parsing exceptions can include raw key bytes, and an inner exception is part of ToString. The stand-in names the type only.
			throw new DeviceAuthenticationException("Failed to load the configured private key. Verify the private key, its path, and its passphrase.", SshExceptionSanitizer.Sanitize(ex));
		}
	}
}
