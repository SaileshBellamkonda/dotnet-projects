// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Reflection;
using System.Text;

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>The first two messages of the channel: what the network process is built from and offers.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshServerHandshake
{
	public const uint VERSION = 1;

	// No protocol has this version: such a hello says why the process will not serve, in place of its names.
	private const uint REFUSED = 0;

	// The longest reason that goes into a message.
	private const int LONGEST_REASON = 512;

	/// <summary>Gets what tells one build of the server from another.</summary>
	/// <value>The informational version of this library.</value>
	public static string Build { get; } =
		typeof(SshServerHandshake).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

	/// <summary>The side of the network process: says hello and waits for the answer.</summary>
	/// <param name="channel">The channel to the monitor.</param>
	/// <param name="manifest">The lines of <see cref="SshServerManifest.Of"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer, or <see langword="null"/> when the monitor refused.</returns>
	/// <exception cref="SshException">Thrown when what arrives cannot be accepted.</exception>
	public static async Task<SshMonitorWelcome?> OfferAsync(Stream channel, IReadOnlyList<string> manifest, CancellationToken cancellationToken = default)
	{
		await WriteAsync(
			channel,
			new SshMonitorHello { ProtocolVersion = VERSION, Build = Build, Manifest = SshServerManifest.Encode(manifest) },
			cancellationToken).ConfigureAwait(false);

		return await SshMonitorCodec.ReadAsync(channel, SshMonitorSender.Monitor, cancellationToken).ConfigureAwait(false) as SshMonitorWelcome;
	}

	/// <summary>The side of a network process that refuses its own identity: says why, and expects no answer.</summary>
	/// <param name="channel">The channel to the monitor.</param>
	/// <param name="reason">The reason in printable US-ASCII, with no secret.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the operation.</returns>
	public static Task RefuseAsync(Stream channel, string reason, CancellationToken cancellationToken = default) =>
		WriteAsync(
			channel,
			new SshMonitorHello { ProtocolVersion = REFUSED, Build = Build, Manifest = SshServerManifest.Encode([reason]) },
			cancellationToken);

	/// <summary>The side of the monitor: takes the hello, compares it and answers it.</summary>
	/// <param name="gate">The gate of the connection, which judges the request.</param>
	/// <param name="channel">The channel from the network process.</param>
	/// <param name="manifest">The lines of the monitor.</param>
	/// <param name="identification">The identification string the monitor holds.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the operation.</returns>
	/// <exception cref="InvalidOperationException">
	/// Thrown when the process says no acceptable hello, or differs in protocol, build or a name.
	/// </exception>
	public static async Task AcceptAsync(
		SshMonitorGate gate,
		Stream channel,
		IReadOnlyList<string> manifest,
		byte[] identification,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(gate);

		if (await gate.ReceiveAsync(channel, cancellationToken).ConfigureAwait(false) is not SshMonitorHello hello)
		{
			throw new InvalidOperationException("The network process did not say hello. One whose registration holds a host key leaves before it does.");
		}

		if (Refusal(hello, manifest) is { } refusal)
		{
			throw new InvalidOperationException("The network process does not fit this server. " + refusal);
		}

		await WriteAsync(
			channel,
			new SshMonitorWelcome { Correlation = hello.Correlation, ServerIdentification = identification },
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>The side of the monitor: sends what the network process needs to know of the connection.</summary>
	/// <param name="channel">The channel of the network process, which was welcomed.</param>
	/// <param name="settings">What is sent.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the operation.</returns>
	public static Task SettleAsync(Stream channel, SshMonitorSettings settings, CancellationToken cancellationToken = default) =>
		WriteAsync(channel, settings, cancellationToken);

	private static string? Refusal(SshMonitorHello hello, IReadOnlyList<string> manifest)
	{
		if (hello.ProtocolVersion == REFUSED)
		{
			string reason = Encoding.UTF8.GetString(hello.Manifest);

			return "It refused its identity. " + (reason.Length > LONGEST_REASON ? reason[..LONGEST_REASON] : reason);
		}

		if (hello.ProtocolVersion != VERSION)
		{
			return string.Create(CultureInfo.InvariantCulture, $"Its protocol version is {hello.ProtocolVersion}, not {VERSION}.");
		}

		return hello.Build == Build
			? SshServerManifest.Difference(manifest, hello.Manifest)
			: "It is another build.";
	}

	private static async Task WriteAsync(Stream channel, SshMonitorMessage message, CancellationToken cancellationToken)
	{
		ArrayBufferWriter<byte> frame = new();
		SshMonitorCodec.Write(message, frame);
		await channel.WriteAsync(frame.WrittenMemory, cancellationToken).ConfigureAwait(false);
		await channel.FlushAsync(cancellationToken).ConfigureAwait(false);
	}
}
