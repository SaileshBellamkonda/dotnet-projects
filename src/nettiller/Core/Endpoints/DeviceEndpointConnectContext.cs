// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// What a connect step is given. This is the only place where the credentials of an endpoint reach the package of its protocol; a capability provider never sees them.
/// </summary>
public sealed class DeviceEndpointConnectContext
{
#pragma warning disable GBNP0003, GBNP0005 // the constructor fills the parts that are still experimental
	internal DeviceEndpointConnectContext(ResolvedEndpoint endpoint, DeviceCredentials credentials, IDeviceChannelProvider? channels, TimeSpan connectionTimeout, TimeProvider timeProvider, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(endpoint);
		ArgumentNullException.ThrowIfNull(credentials);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(logger);

		Endpoint = endpoint;
		Credentials = credentials;
		Channels = channels;
		ConnectionTimeout = connectionTimeout;
		TimeProvider = timeProvider;
		Logger = logger;
	}
#pragma warning restore GBNP0003, GBNP0005

	/// <summary>Gets the endpoint to connect to.</summary>
	[Experimental("GBNP0003", Message = "The resolved endpoint is experimental and may change in a minor release.")]
	public ResolvedEndpoint Endpoint { get; }

	/// <summary>Gets the credentials, with every secret reference decoded. They are known to the masker.</summary>
	public DeviceCredentials Credentials { get; }

	/// <summary>Gets the channels of the connection that carries the protocol, set when its carrier is <see cref="EndpointCarrier.Channel"/> and <see langword="null"/> otherwise.</summary>
	[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer package yet and may change in a minor release.")]
	public IDeviceChannelProvider? Channels { get; }

	/// <summary>Gets the longest the connect may take.</summary>
	public TimeSpan ConnectionTimeout { get; }

	/// <summary>Gets the clock that the connect step uses.</summary>
	public TimeProvider TimeProvider { get; }

	/// <summary>Gets the logger of the connect step.</summary>
	public ILogger Logger { get; }
}
