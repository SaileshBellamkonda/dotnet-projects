// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Builds a <see cref="SshConnectionContext"/> from configured <see cref="SshOptions"/> merged with an optional
/// per-request connection override.
/// </summary>
/// <remarks>
/// This type is deliberately public rather than internal so its merge, validation, and authentication-method
/// construction logic can be unit tested directly, without a live network connection or dependency-injection
/// container.
/// </remarks>
/// <seealso cref="SshConnectionContext"/>
/// <seealso cref="SshOptions"/>
public static class SshConnectionFactory
{
	/// <summary>
	/// Builds a connection context ready to pass to an SSH.NET client, merging configuration with an optional
	/// per-request override and validating the result.
	/// </summary>
	/// <param name="options">The configured SSH options. Must not be <see langword="null"/>.</param>
	/// <param name="overrides">An optional per-request connection override.</param>
	/// <param name="logger">An optional logger used to record host key verification warnings and mismatches.</param>
	/// <returns>A <see cref="SshConnectionContext"/> ready for use.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown when <paramref name="overrides"/> is supplied while <see cref="SshOptions.AllowRequestConnectionOverride"/>
	/// is <see langword="false"/>; when the merged host, username, or authentication is missing; when the merged
	/// port is out of range; when host key verification is <see cref="SshHostKeyVerificationMode.Strict"/> and no
	/// trusted fingerprint is configured for the merged host; or when a configured private key cannot be loaded.
	/// </exception>
	public static SshConnectionContext Create(SshOptions options, SshConnectionOverrideV1? overrides, ILogger? logger)
	{
		ArgumentNullException.ThrowIfNull(options);

		bool requestsOverride = overrides is { Host: not null } or { Port: not null };
		if (requestsOverride && !options.AllowRequestConnectionOverride)
		{
			throw new StepFailureException(
				"SSH connection overrides are disabled by configuration (SshOptions.AllowRequestConnectionOverride).",
				failureDetails: null);
		}

		(string? host, int port) = MergeTarget(options, overrides);
		string? username = options.Username;

		if (string.IsNullOrWhiteSpace(host))
		{
			throw new StepFailureException(
				"SSH host is not configured. Set SshOptions.Host or supply SshConnectionOverrideV1.Host.",
				failureDetails: null);
		}

		if (string.IsNullOrWhiteSpace(username))
		{
			throw new StepFailureException("SSH username is not configured. Set SshOptions.Username.", failureDetails: null);
		}

		if (port is < 1 or > 65535)
		{
			throw new StepFailureException($"SSH port {port} is out of range (1-65535).", failureDetails: null);
		}

		if (options.HostKeyVerification == SshHostKeyVerificationMode.Strict
			&& !options.HostKeyFingerprints.ContainsKey(host))
		{
			throw new StepFailureException(
				$"No trusted host key fingerprint is configured for '{host}'. Add " +
				$"SshOptions:HostKeyFingerprints:{host} (SHA256 base64), or set SshOptions:HostKeyVerification to " +
				"AcceptAny in a non-production configuration to discover it via the Ssh/TestConnection step.",
				failureDetails: null);
		}

		List<IDisposable> disposables = [];
		try
		{
			List<AuthenticationMethod> authenticationMethods = BuildAuthenticationMethods(options, username, disposables);
			if (authenticationMethods.Count == 0)
			{
				throw new StepFailureException(
					"SSH authentication is not configured. Set SshOptions.PrivateKey, SshOptions.PrivateKeyPath, or SshOptions.Password.",
					failureDetails: null);
			}

			ConnectionInfo connectionInfo = new(host, port, username, [.. authenticationMethods])
			{
				Timeout = options.ConnectionTimeout,
			};
			options.ConfigureConnectionInfo?.Invoke(connectionInfo);

			return new SshConnectionContext(connectionInfo, host, port, options, disposables, logger);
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

	/// <summary>
	/// Merges the configured host and port with an optional per-request override.
	/// </summary>
	/// <param name="options">The configured SSH options. Must not be <see langword="null"/>.</param>
	/// <param name="overrides">An optional per-request connection override.</param>
	/// <returns>The merged host, which may be <see langword="null"/> if neither source configures one, and the merged port.</returns>
	/// <remarks>
	/// Performs no validation and does not enforce <see cref="SshOptions.AllowRequestConnectionOverride"/>; it exists
	/// so callers that need the merged target before a connection is attempted — such as a connectivity probe
	/// reporting a transport failure — do not duplicate <see cref="Create"/>'s merge logic.
	/// </remarks>
	public static (string? Host, int Port) MergeTarget(SshOptions options, SshConnectionOverrideV1? overrides)
	{
		ArgumentNullException.ThrowIfNull(options);

		return (overrides?.Host ?? options.Host, overrides?.Port ?? options.Port);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "A configured private key may fail to parse for many SSH.NET- and format-specific reasons; all are reported uniformly without echoing the inner exception message, which can include key bytes.")]
	private static List<AuthenticationMethod> BuildAuthenticationMethods(SshOptions options, string username, List<IDisposable> disposables)
	{
		List<AuthenticationMethod> authenticationMethods = [];
		List<IPrivateKeySource> keySources = [];

		if (!string.IsNullOrEmpty(options.PrivateKey))
		{
			keySources.Add(LoadPrivateKey(
				() => new MemoryStream(Encoding.UTF8.GetBytes(options.PrivateKey)), options.PrivateKeyPassphrase, disposables));
		}

		if (!string.IsNullOrEmpty(options.PrivateKeyPath))
		{
			keySources.Add(LoadPrivateKey(
				() => File.OpenRead(options.PrivateKeyPath), options.PrivateKeyPassphrase, disposables));
		}

		if (keySources.Count > 0)
		{
			PrivateKeyAuthenticationMethod keyAuthentication = new(username, [.. keySources]);
			disposables.Add(keyAuthentication);
			authenticationMethods.Add(keyAuthentication);
		}

		if (!string.IsNullOrEmpty(options.Password))
		{
			PasswordAuthenticationMethod passwordAuthentication = new(username, options.Password);
			disposables.Add(passwordAuthentication);
			authenticationMethods.Add(passwordAuthentication);

			if (options.AllowKeyboardInteractive)
			{
				string password = options.Password;
				KeyboardInteractiveAuthenticationMethod keyboardInteractiveAuthentication = new(username);
				keyboardInteractiveAuthentication.AuthenticationPrompt += (_, e) => Internal.KeyboardInteractivePrompts.Answer(e, password);
				disposables.Add(keyboardInteractiveAuthentication);
				authenticationMethods.Add(keyboardInteractiveAuthentication);
			}
		}

		return authenticationMethods;
	}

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
		catch (Exception ex)
		{
			// Deliberately not ex.Message: SSH.NET's key-parsing exceptions can include raw key bytes.
			throw new StepFailureException(
				"Failed to load the configured SSH private key. Verify SshOptions.PrivateKey / PrivateKeyPath and SshOptions.PrivateKeyPassphrase.",
				ex);
		}
	}
}
