// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// Opens connections to a <see cref="LoopbackDevice"/> for the client: the factory registered under <see cref="TRANSPORT_NAME"/>.
/// </summary>
/// <remarks>
/// <para>
/// The factory refuses what the transport cannot serve before it connects to anything, with an exception of the core and a fixed message that quotes no value of the request: a connection without a shell
/// (<see cref="DeviceTransportRequest.OpenShell"/> is <see langword="false"/>) and a request that is not valid, among them a port outside 1 to 65535. The device has no address, but the request still needs a port, because
/// the sample is shaped like a TCP service: the client refuses a device type of a custom transport that has no port before it asks the factory, and the request validates it again. The user name and the password of the
/// request are not used, because the loopback device has no login.
/// </para>
/// <para>
/// The factory is public so that a host can register it without the verbs of the sample (<c>UseCustomProtocol(owner, SampleTransportFactory.Descriptor, factory)</c>) and a test can open it; the transport it returns is not, because the host sees it
/// only as an <see cref="IDeviceTransport"/>. Like every custom transport it is used by the credential domain that selects it with <c>UseCustomProtocol</c>, which is the consent to use it.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class SampleTransportFactory : IDeviceTransportFactory
{
	/// <summary>The name of the transport: the name of the factory, and the key of its <see cref="TransportDescriptor"/>.</summary>
	public const string TRANSPORT_NAME = "sample";

	/// <summary>The message of the refusal of a connection without a shell.</summary>
	public const string NO_SHELL_MESSAGE = "The sample transport always carries the interactive channel, so a connection without one is not available.";

	private readonly LoopbackDevice _device;

	/// <summary>Initializes a new instance of the <see cref="SampleTransportFactory"/> class.</summary>
	/// <param name="device">The device every connection of the factory is made to.</param>
	/// <exception cref="ArgumentNullException"><paramref name="device"/> is <see langword="null"/>.</exception>
	public SampleTransportFactory(LoopbackDevice device)
	{
		ArgumentNullException.ThrowIfNull(device);

		_device = device;
	}

	/// <summary>Gets the description of the sample transport that a host registers with the factory.</summary>
	/// <value>
	/// A descriptor whose key is <see cref="TRANSPORT_NAME"/>, that needs no user name and no secret (the loopback device has no login), authenticates in the transport, keeps the defaults of carrying a file channel and a connection without a shell (so that a
	/// transfer reaches the transport, which refuses a connection without a shell with <see cref="NO_SHELL_MESSAGE"/>), and is reported to the telemetry as <c>other</c>, because a custom transport has no name of its own there.
	/// </value>
	public static TransportDescriptor Descriptor { get; } = new()
	{
		Key = TRANSPORT_NAME,
		RequiresUsername = false,
		AcceptedSecrets = TransportSecretKinds.None,
		Login = TransportLoginStyle.TransportAuthenticated,
	};

	/// <inheritdoc/>
	public string Name => TRANSPORT_NAME;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceUnsupportedException">The request asks for a connection without a shell (<see cref="DeviceTransportRequest.OpenShell"/> is <see langword="false"/>), which the transport cannot serve; nothing was opened.</exception>
	/// <exception cref="ArgumentException">The request is not valid (<see cref="DeviceTransportRequest.Validate"/>), for example because its port is outside 1 to 65535; the message names the members and never their values.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!request.OpenShell)
		{
			throw new DeviceUnsupportedException(NO_SHELL_MESSAGE);
		}

		IReadOnlyList<string> problems = request.Validate();
		if (problems.Count > 0)
		{
			throw new ArgumentException(string.Join(' ', problems), nameof(request));
		}

		cancellationToken.ThrowIfCancellationRequested();

		// The connection is the last thing that is made: from here on nothing can fail, so there is nothing to release.
		return ValueTask.FromResult<IDeviceTransport>(SampleTransport.Start(_device, request));
	}
}
