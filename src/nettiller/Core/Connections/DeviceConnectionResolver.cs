// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Merges the options of a credential domain, the addressed target and the credential sources into the connection a call opens.
/// </summary>
/// <remarks>
/// <para>
/// Resolution has two steps. <see cref="ResolveTarget"/> decides where the call goes (host, port, device type, transport, identity) and needs no secret. <see cref="ResolveConnectionAsync"/> adds the
/// credentials and builds the options of the session. Both fail with the exception types of the core and with messages that carry no secret and no device text, and neither opens a socket or reads a
/// key file.
/// </para>
/// <para>
/// The host, port and device type of the target win over the defaults of the options; the port that neither names is the default port of the session protocol of the credential domain (<see cref="TransportDescriptor.DefaultPort"/>), which the
/// protocol package supplies from its options or its constant, so the core holds no port number. The resolver is also the <see cref="IDeviceEndpointResolver"/> of the credential domain: <see cref="TryResolve"/> answers where a call goes by the same port rule, for the layers above the client.
/// The device type names a platform and no protocol: the credential domain selects the one session protocol, and a
/// device type whose platform does not accept the login style of that protocol is refused
/// (<see cref="PlatformDescriptor.AcceptedLogins"/>), as is a domain that selected none. Credential precedence is
/// <see cref="DeviceTarget.Credentials"/>, then the result of the credential provider, then the options. The first source that supplies a <see cref="DeviceCredentials"/> replaces the lower ones
/// <b>entirely</b> (user name, password, enable secret and key material together), so the user name of one source is never combined with the password or key of another. The credential provider is asked only
/// when the target carries no credentials, and a keyed credential domain never falls back to the provider of another domain.
/// </para>
/// <para>
/// The credentials that the chosen source supplies are judged by the <see cref="TransportDescriptor"/> of the session protocol of the credential domain, not by the device type: the descriptor says whether
/// a user name is required and which kinds of secret the protocol authenticates with (<see cref="TransportDescriptor.RequiresUsername"/> and <see cref="TransportDescriptor.AcceptedSecrets"/>), and the core has one fixed text for each
/// requirement. A descriptor that makes no statement about the secrets leaves the credentials unjudged: the factory of the transport validates what its protocol needs.
/// </para>
/// <para>
/// After the source is chosen and the credentials are checked, the password, the enable secret, the private key and its passphrase of that source are decoded when they are secret references (the whole value has the form
/// <c>secret:&lt;scheme&gt;:&lt;reference&gt;</c>, see <see cref="ISecretDecoder"/>), by the decoders of the domain (<see cref="SecretDecoders"/>); every other value is a literal and is used as it is. Each reference is decoded once for each
/// resolution and nothing is kept, so a secret that was rotated is picked up by the next call. The user name and the key path are never decoded. A reference that cannot be decoded fails the resolution with a
/// <see cref="DeviceAuthenticationException"/> whose fixed text names the scheme and never the reference or the value.
/// </para>
/// </remarks>
internal sealed class DeviceConnectionResolver : IDeviceEndpointResolver
{
	private const int MIN_PORT = 1;

	private const int MAX_PORT = 65535;

	private const string NO_DEFAULT_PORT_MESSAGE = "The device port is not configured, and the session protocol of this credential domain has no default port. Set DeviceTarget.Port or NetTillerOptions.Port.";

	internal const string DEVICE_TYPE_REQUIRED_MESSAGE = "The device type is not configured. Set DeviceTarget.DeviceType or NetTillerOptions.DeviceType.";

	internal const string USER_NAME_REQUIRED_MESSAGE = "The device user name is not configured. Set NetTillerOptions.Username, supply DeviceTarget.Credentials, or register an IDeviceCredentialProvider.";

	private const string PASSWORD_REQUIRED_MESSAGE = "Device authentication is not configured. Set NetTillerOptions.Password, supply DeviceTarget.Credentials, or register an IDeviceCredentialProvider.";

	private const string PRIVATE_KEY_REQUIRED_MESSAGE = "Device authentication is not configured. Provide a private key or a private key path.";

	private const string PASSWORD_OR_PRIVATE_KEY_REQUIRED_MESSAGE = "Device authentication is not configured. Provide a private key, a private key path, or a password.";

	private const string PRIVATE_KEY_REFUSED_MESSAGE = "Key-based authentication is not supported by the session protocol of this credential domain. Use a password instead, or select a protocol that accepts a private key with the matching Use...Protocol verb.";

	private const string PASSWORD_REFUSED_MESSAGE = "Password authentication is not supported by the session protocol of this credential domain. Use a private key instead, or select a protocol that accepts a password with the matching Use...Protocol verb.";

	private readonly NetTillerOptions _options;

	private readonly DeviceDriverRegistry _registry;

	private readonly IDeviceCredentialProvider? _credentialProvider;

	private readonly TimeProvider _timeProvider;

	private readonly ILogger? _logger;

	private readonly ICliOutputParser? _outputParser;

	private readonly NetTillerTelemetry _telemetry;

	private readonly ISessionTranscriptSink? _transcriptSink;

	private readonly SecretDecoders _secretDecoders;

	private readonly TransportDescriptor? _transport;

	private readonly ISessionWriteGate? _writeGate;

	private readonly ConfigRedaction? _outputRedaction;

	/// <summary>Initializes a new instance of the <see cref="DeviceConnectionResolver"/> class.</summary>
	/// <param name="options">The options of the credential domain.</param>
	/// <param name="registry">The driver registry that knows the device types.</param>
	/// <param name="credentialProvider">The credential provider of the domain, or <see langword="null"/>.</param>
	/// <param name="timeProvider">The time source of the session.</param>
	/// <param name="logger">The logger of the session, or <see langword="null"/>.</param>
	/// <param name="outputParser">The structured-output parser of the domain, or <see langword="null"/>.</param>
	/// <param name="telemetry">The telemetry that counts abandoned closes.</param>
	/// <param name="transcriptSink">The sink that receives the transcript of every session the resolved connections open, or <see langword="null"/> for none.</param>
	/// <param name="secretDecoders">The secret decoders of the domain, or <see langword="null"/> for none; a reference is then refused, never used as it is.</param>
	/// <param name="transport">The descriptor of the session protocol the credential domain selected, or <see langword="null"/> when it selected none, in which case every target is refused; it is carried on every device and connection the resolver produces.</param>
	/// <param name="writeGate">The gate that judges the text every session the resolved connections open writes for its caller, or <see langword="null"/> for none.</param>
	/// <param name="outputRedaction">The redaction of the device text that every session the resolved connections open hands to its caller, or <see langword="null"/> to hand it over as printed.</param>
	internal DeviceConnectionResolver(
		NetTillerOptions options,
		DeviceDriverRegistry registry,
		IDeviceCredentialProvider? credentialProvider,
		TimeProvider timeProvider,
		ILogger? logger,
		ICliOutputParser? outputParser,
		NetTillerTelemetry telemetry,
		ISessionTranscriptSink? transcriptSink = null,
		SecretDecoders? secretDecoders = null,
		TransportDescriptor? transport = null,
		ISessionWriteGate? writeGate = null,
		ConfigRedaction? outputRedaction = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(registry);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(telemetry);

		_options = options;
		_registry = registry;
		_credentialProvider = credentialProvider;
		_timeProvider = timeProvider;
		_logger = logger;
		_outputParser = outputParser;
		_telemetry = telemetry;
		_transcriptSink = transcriptSink;
		_secretDecoders = secretDecoders ?? SecretDecoders.None;
		_transport = transport;
		_writeGate = writeGate;
		_outputRedaction = outputRedaction;
	}

	/// <summary>Decides where a call goes.</summary>
	/// <param name="target">The addressed device.</param>
	/// <returns>The device, without credentials, with the descriptor of the session protocol of the credential domain.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The device key of the target is blank or too long.</exception>
	/// <exception cref="DeviceConnectionException">The host is missing, the port is out of range, or no port is configured and the session protocol of the credential domain has no default port.</exception>
	/// <exception cref="DeviceUnsupportedException">The device type is missing or is not registered, the credential domain selected no session protocol, or the driver of the device type does not support the protocol of the domain; the last two messages are fixed.</exception>
	/// <remarks>The device type is judged before the protocol, and the protocol before the port, so that a domain without a
	/// protocol is not told about a port. The port is the one of the target, else the one of the options, else the default
	/// port of the descriptor of the session protocol of the credential domain (the port of the protocol option
	/// <c>DefaultPort</c>, else the constant of the protocol, which its package filled in). A protocol whose descriptor
	/// declares no default port has none, so the port must be given.</remarks>
	internal ResolvedDevice ResolveTarget(DeviceTarget target)
	{
		ArgumentNullException.ThrowIfNull(target);

		string? deviceKey = DeviceIdentity.Normalize(target.DeviceKey);

		string? host = FirstNonBlank(target.Host, _options.Host);
		if (host is null)
		{
			throw new DeviceConnectionException("The device host is not configured. Set DeviceTarget.Host or NetTillerOptions.Host.");
		}

		string? deviceType = FirstNonBlank(target.DeviceType, _options.DeviceType);
		if (deviceType is null)
		{
			throw new DeviceUnsupportedException(DEVICE_TYPE_REQUIRED_MESSAGE);
		}

		TransportDescriptor transport = _registry.RequireProtocol(deviceType, _transport);
		int port = PortOf(target) ?? throw new DeviceConnectionException(NO_DEFAULT_PORT_MESSAGE);
		if (port is < MIN_PORT or > MAX_PORT)
		{
			throw new DeviceConnectionException($"The device port {port} is out of range ({MIN_PORT}-{MAX_PORT}).");
		}

		return new ResolvedDevice(host, port, deviceType, transport, deviceKey, DeviceIdentity.KeyOf(host, port, deviceKey));
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The endpoint is decided by the same port rule as <see cref="ResolveTarget"/> and by nothing else: the device type is not looked up and the driver is not asked, so the answer does not depend on whether the call will be accepted.
	/// </remarks>
	public bool TryResolve(DeviceTarget target, [NotNullWhen(true)] out DeviceEndpoint? endpoint)
	{
		ArgumentNullException.ThrowIfNull(target);

		string? host = FirstNonBlank(target.Host, _options.Host);
		if (host is not null && PortOf(target) is { } port and >= MIN_PORT and <= MAX_PORT)
		{
			endpoint = new DeviceEndpoint(host, port);
			return true;
		}

		endpoint = null;
		return false;
	}

	/// <summary>Decides the port of a target: the port of the target, else the port of the options, else the default port of the session protocol of the credential domain.</summary>
	/// <param name="target">The addressed device.</param>
	/// <returns>The port, which is not checked for its range, or <see langword="null"/> when neither the target nor the options name one and the credential domain has no protocol or a protocol without a default port.</returns>
	/// <remarks>This is the one place where the port of a call is decided, for <see cref="ResolveTarget"/> and for <see cref="TryResolve"/>. The core holds no port number: the default comes from the descriptor of the protocol.</remarks>
	private int? PortOf(DeviceTarget target) => target.Port ?? _options.Port ?? _transport?.DefaultPort;

	/// <summary>Adds the credentials to a resolved device and builds the options of the session.</summary>
	/// <param name="device">The resolved device.</param>
	/// <param name="target">The addressed device, which can carry credentials.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the options of one session.</returns>
	/// <exception cref="DeviceAuthenticationException">The descriptor requires a user name and it is missing, or none of
	/// the kinds of secret that the descriptor accepts is configured; or a secret reference cannot be decoded (no decoder
	/// serves its scheme, the decoder has no value or fails, or the value is too long or holds a character it may not
	/// hold), with fixed text that quotes neither the reference nor the value.</exception>
	/// <exception cref="DeviceUnsupportedException">A secret of a kind that the descriptor does not accept is configured (a private key for a protocol that takes a password only, or a password for one that takes a private key only).</exception>
	/// <remarks>
	/// <para>The credentials are judged by the descriptor of the session protocol of the credential domain (see
	/// <see cref="TransportDescriptor"/>); a descriptor that makes no statement (<see cref="TransportSecretKinds.None"/>
	/// and no required user name) gets whatever is configured, and the factory of the transport validates what its protocol
	/// needs (an <see cref="IDeviceTransportFactory"/> reports a missing credential with a
	/// <see cref="DeviceAuthenticationException"/>).</para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal async ValueTask<DeviceConnectionOptions> ResolveConnectionAsync(ResolvedDevice device, DeviceTarget target, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(target);

		DeviceCredentials? source = target.Credentials;
		if (source is null && _credentialProvider is not null)
		{
			source = await _credentialProvider.GetCredentialsAsync(target, cancellationToken).ConfigureAwait(false);
		}

		string? username = source is null ? _options.Username : source.Username;
		string? password = source is null ? _options.Password : source.Password;
		string? secret = source is null ? _options.PrivilegedModeSecret : source.PrivilegedModeSecret;
		string? privateKey = source is null ? _options.PrivateKey : source.PrivateKey;
		string? privateKeyPassphrase = source is null ? _options.PrivateKeyPassphrase : source.PrivateKeyPassphrase;
		string? privateKeyPath = source is null ? _options.PrivateKeyPath : null;

		CheckCredentials(device.Transport, username, password, privateKey, privateKeyPath);

		// The credentials are checked first and decoded after that, so a call that is refused anyway does not query a vault. Only the members of the source that was chosen are decoded, each reference once, and the user name and the
		// key path never are. Nothing is kept: a rotated secret is picked up by the next resolution.
		password = await _secretDecoders.ResolveAsync(password, SecretMember.Password, cancellationToken).ConfigureAwait(false);
		secret = await _secretDecoders.ResolveAsync(secret, SecretMember.PrivilegedModeSecret, cancellationToken).ConfigureAwait(false);
		privateKey = await _secretDecoders.ResolveAsync(privateKey, SecretMember.PrivateKey, cancellationToken).ConfigureAwait(false);
		privateKeyPassphrase = await _secretDecoders.ResolveAsync(privateKeyPassphrase, SecretMember.PrivateKeyPassphrase, cancellationToken).ConfigureAwait(false);

		return new DeviceConnectionOptions
		{
			Host = device.Host,
			Port = device.Port,
			DeviceType = device.DeviceType,
			Username = username?.Trim(),
			Password = password,
			PrivilegedModeSecret = secret,
			PrivateKey = privateKey,
			PrivateKeyPath = privateKeyPath,
			PrivateKeyPassphrase = privateKeyPassphrase,
			EnterSequence = ResolveEnterSequence(target.EnterSequence, device.DeviceType),
			ConnectionTimeout = _options.ConnectionTimeout,
			SessionCloseTimeout = _options.SessionCloseTimeout,
			ReadTimeout = _options.ReadTimeout,
			ConfigReadTimeout = _options.ConfigReadTimeout,
			MaxBufferedOutputLength = _options.MaxBufferedOutputLength,
			OutputParser = _outputParser,
			TimeProvider = _timeProvider,
			Logger = _logger ?? NullLogger.Instance,
			MeterFactory = _telemetry.Metrics.MeterFactory,
			DriverRegistry = _registry,
			Transport = device.Transport,
			OnSessionCloseAbandoned = OnSessionCloseAbandoned,
			TranscriptSink = _transcriptSink,
			WriteGate = _writeGate,
			OutputRedaction = _outputRedaction,
		};
	}

	/// <summary>Chooses the Enter sequence that the settings of the credential domain and of the device give a device type.</summary>
	/// <param name="hostValue">The setting of the device (<see cref="DeviceTarget.EnterSequence"/>), already in characters, or <see langword="null"/>.</param>
	/// <param name="deviceType">The device type of the call, or the one that a probe is hinted with.</param>
	/// <returns>The characters, or <see langword="null"/> when no setting applies and the driver decides.</returns>
	/// <exception cref="ArgumentException">A value of the options is not valid; the options validator reports it at start-up first.</exception>
	/// <remarks>The order is: the device, the entry of <see cref="NetTillerOptions.EnterSequences"/> for the device type (or for the name of its platform, when the type is an alias), <see cref="NetTillerOptions.EnterSequence"/>.</remarks>
	internal string? ResolveEnterSequence(string? hostValue, string deviceType)
	{
		if (hostValue is not null)
		{
			return hostValue;
		}

		if (_options.EnterSequences.Count > 0)
		{
			if (_options.EnterSequences.TryGetValue(deviceType, out string? mapped)
				|| (_registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform) && _options.EnterSequences.TryGetValue(platform.Name, out mapped)))
			{
				return EnterSequenceText.Parse(mapped, nameof(NetTillerOptions.EnterSequences));
			}
		}

		return _options.EnterSequence is { } scalar ? EnterSequenceText.Parse(scalar, nameof(NetTillerOptions.EnterSequence)) : null;
	}

	/// <summary>Judges the credentials of the chosen source by the requirements of the session protocol of the credential domain.</summary>
	/// <param name="transport">The descriptor of the session protocol.</param>
	/// <param name="username">The user name.</param>
	/// <param name="password">The password, before it is decoded.</param>
	/// <param name="privateKey">The private key material, before it is decoded.</param>
	/// <param name="privateKeyPath">The path of the private key file.</param>
	/// <exception cref="DeviceAuthenticationException">A required user name is blank, or none of the accepted kinds of secret is configured; the text is fixed for each requirement.</exception>
	/// <exception cref="DeviceUnsupportedException">A secret of a kind that the protocol does not accept is configured.</exception>
	/// <remarks>The checks run in this order: the user name, the secrets of a refused kind, the absence of every accepted secret. A descriptor with <see cref="TransportSecretKinds.None"/> makes no statement about the secrets.</remarks>
	private static void CheckCredentials(TransportDescriptor transport, string? username, string? password, string? privateKey, string? privateKeyPath)
	{
		if (transport.RequiresUsername && string.IsNullOrWhiteSpace(username))
		{
			throw new DeviceAuthenticationException(USER_NAME_REQUIRED_MESSAGE);
		}

		TransportSecretKinds accepted = transport.AcceptedSecrets;
		if (accepted == TransportSecretKinds.None)
		{
			return;
		}

		bool hasPassword = !string.IsNullOrEmpty(password);
		bool hasPrivateKey = !string.IsNullOrEmpty(privateKey) || !string.IsNullOrEmpty(privateKeyPath);
		bool acceptsPassword = accepted.HasFlag(TransportSecretKinds.Password);
		bool acceptsPrivateKey = accepted.HasFlag(TransportSecretKinds.PrivateKey);

		// A secret of a kind the protocol cannot use is refused instead of being ignored.
		if (hasPrivateKey && !acceptsPrivateKey)
		{
			throw new DeviceUnsupportedException(PRIVATE_KEY_REFUSED_MESSAGE);
		}

		if (hasPassword && !acceptsPassword)
		{
			throw new DeviceUnsupportedException(PASSWORD_REFUSED_MESSAGE);
		}

		if (!hasPassword && !hasPrivateKey)
		{
			throw new DeviceAuthenticationException((acceptsPassword, acceptsPrivateKey) switch
			{
				(true, true) => PASSWORD_OR_PRIVATE_KEY_REQUIRED_MESSAGE,
				(true, false) => PASSWORD_REQUIRED_MESSAGE,
				_ => PRIVATE_KEY_REQUIRED_MESSAGE,
			});
		}
	}

	private static string? FirstNonBlank(string? first, string? second) =>
		!string.IsNullOrWhiteSpace(first) ? first.Trim() : !string.IsNullOrWhiteSpace(second) ? second.Trim() : null;

	/// <summary>Counts a session close that was abandoned (see <see cref="NetTillerOptions.SessionCloseTimeout"/>), tagged with the bounded device type.</summary>
	/// <param name="deviceType">The device type of the connection.</param>
	private void OnSessionCloseAbandoned(string deviceType) => _telemetry.Metrics.SessionDisposeAbandoned(deviceType);
}
