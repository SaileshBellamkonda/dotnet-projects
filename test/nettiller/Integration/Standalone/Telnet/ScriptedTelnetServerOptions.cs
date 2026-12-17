// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Threading.Channels;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The behaviour switches of a <see cref="ScriptedTelnetServer"/>.
/// </summary>
internal sealed record ScriptedTelnetServerOptions
{
	/// <summary>The accounts the server accepts, keyed by user name.</summary>
	public IReadOnlyDictionary<string, string> Accounts { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		[ScriptedCredentials.USER] = ScriptedCredentials.PASSWORD,
	};

	/// <summary>How the server simulates (or skips) the Telnet login exchange.</summary>
	public ScriptedTelnetLoginMode LoginMode { get; init; } = ScriptedTelnetLoginMode.UsernamePassword;

	/// <summary>Extra text (a MOTD or authorized-access banner) sent before the user name prompt; <see langword="null"/> for none.</summary>
	public string? Banner { get; init; }

	/// <summary>The user name prompt text.</summary>
	public string UsernamePrompt { get; init; } = "Username: ";

	/// <summary>The password prompt text.</summary>
	public string PasswordPrompt { get; init; } = "Password: ";

	/// <summary>
	/// How long the server waits between the device closing its own command loop and shutting down its side of the socket. A real network operating
	/// system needs a moment between echoing <c>exit</c> and closing the connection.
	/// </summary>
	public TimeSpan CloseDelay { get; init; } = TimeSpan.FromMilliseconds(100);

	/// <summary>
	/// How much simulated time the server lets a script run after each line to flush delayed chunks. The scripts run on a fake clock, so this costs no
	/// real time, but it also spends the transcript's fake-time fuse: keep it small unless a script needs a long simulated delay.
	/// </summary>
	public TimeSpan DelayedOutputWindow { get; init; } = TimeSpan.FromSeconds(2);

	/// <summary>
	/// A predicate that selects the (post-login) lines the server swallows without answering, to keep a command "running" for as long as the client
	/// waits. <see langword="null"/> forwards every line to the device.
	/// </summary>
	public Func<string, bool>? Stall { get; init; }

	/// <summary>Whether the server echoes a stalled line back before it falls silent.</summary>
	public bool EchoStalledLines { get; init; } = true;

	/// <summary>
	/// A predicate that, for a (post-login) line, selects an abrupt close instead of an answer: the server resets the connection without a response and
	/// without a graceful FIN, so the client observes a broken connection rather than a clean close.
	/// </summary>
	public Func<string, bool>? DisconnectOnLine { get; init; }
}
