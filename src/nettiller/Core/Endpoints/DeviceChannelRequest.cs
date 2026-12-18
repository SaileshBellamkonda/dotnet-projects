// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>What to open on a connection: one command, one named service or one forwarded TCP connection.</summary>
/// <remarks>
/// <para>
/// <see cref="Value"/> can hold a command text or an address. It is never logged and never put in a metric or a span, and
/// <see cref="ToString"/> leaves it out.
/// </para>
/// </remarks>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public sealed record DeviceChannelRequest
{
	/// <summary>Gets the kind of channel.</summary>
	/// <value>The kind.</value>
	public required DeviceChannelKind Kind { get; init; }

	/// <summary>Gets what the channel is opened for.</summary>
	/// <value>The command text (<see cref="DeviceChannelKind.Command"/>), the service name (<see cref="DeviceChannelKind.Service"/>) or
	/// <c>host:port</c> (<see cref="DeviceChannelKind.Forward"/>), where the port follows the last colon.</value>
	public required string Value { get; init; }

	/// <summary>Gets the largest number of received bytes that the channel holds unread.</summary>
	/// <value>A positive number, or <see langword="null"/> for the limit of the provider.</value>
	public int? MaxBufferedBytes { get; init; }

	/// <summary>Makes the request for one command.</summary>
	/// <param name="text">The command.</param>
	/// <returns>The request.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="text"/> is <see langword="null"/> or white space.</exception>
	public static DeviceChannelRequest ForCommand(string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(text);
		return new() { Kind = DeviceChannelKind.Command, Value = text };
	}

	/// <summary>Makes the request for a named service of the device.</summary>
	/// <param name="name">The name of the service.</param>
	/// <returns>The request.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is <see langword="null"/> or white space.</exception>
	public static DeviceChannelRequest ForService(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		return new() { Kind = DeviceChannelKind.Service, Value = name };
	}

	/// <summary>Makes the request for a TCP connection that the device opens.</summary>
	/// <param name="host">The host that the device connects to.</param>
	/// <param name="port">The port, from 1 to 65535.</param>
	/// <returns>The request.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="host"/> is <see langword="null"/> or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="port"/> is not from 1 to 65535.</exception>
	public static DeviceChannelRequest ForForward(string host, int port)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(host);
		ArgumentOutOfRangeException.ThrowIfLessThan(port, IPEndPoint.MinPort + 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(port, IPEndPoint.MaxPort);
		return new() { Kind = DeviceChannelKind.Forward, Value = string.Create(CultureInfo.InvariantCulture, $"{host}:{port}") };
	}

	/// <summary>Checks a request that was not made by a factory.</summary>
	/// <returns>One text for each problem, none of which holds <see cref="Value"/>; empty when the request can be opened.</returns>
	public IReadOnlyList<string> Validate()
	{
		List<string> problems = [];

		if (!Enum.IsDefined(Kind))
		{
			problems.Add($"{nameof(Kind)}: is not a known kind.");
		}

		if (string.IsNullOrWhiteSpace(Value))
		{
			problems.Add($"{nameof(Value)}: must not be blank.");
		}
		else if (Kind == DeviceChannelKind.Forward && !IsHostAndPort(Value))
		{
			problems.Add($"{nameof(Value)}: must be host:port with a port from 1 to 65535.");
		}

		if (MaxBufferedBytes <= 0)
		{
			problems.Add($"{nameof(MaxBufferedBytes)}: must be positive.");
		}

		return problems;
	}

	/// <summary>Gives the kind and the limit of the request, without <see cref="Value"/>.</summary>
	/// <returns>The text.</returns>
	public override string ToString() =>
		string.Create(CultureInfo.InvariantCulture, $"{nameof(DeviceChannelRequest)} {{ Kind = {Kind}, MaxBufferedBytes = {MaxBufferedBytes} }}");

	private static bool IsHostAndPort(string value)
	{
		int colon = value.LastIndexOf(':');
		return colon > 0
			&& !string.IsNullOrWhiteSpace(value[..colon])
			&& int.TryParse(value.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int port)
			&& port is > IPEndPoint.MinPort and <= IPEndPoint.MaxPort;
	}
}
