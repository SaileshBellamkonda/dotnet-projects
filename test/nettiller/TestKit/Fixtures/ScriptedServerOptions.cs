// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// The behaviour switches of a <see cref="ScriptedSshServer"/>.
/// </summary>
internal sealed record ScriptedServerOptions
{
	/// <summary>The accounts the server accepts (password authentication only), keyed by user name.</summary>
	public IReadOnlyDictionary<string, string> Accounts { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		[ScriptedCredentials.USER] = ScriptedCredentials.PASSWORD,
	};

	/// <summary>
	/// Whether the server reads the part of the login name after a plus sign as login options and accepts the account named before it, as RouterOS does (<c>admin+ct512w1000h</c> logs in as <c>admin</c>).
	/// <see langword="false"/> (the default) compares the whole name with the accounts, as every other platform does. <see cref="ScriptedSshServer.LoginNames"/> keeps the name as the client sent it and <see cref="ScriptedSshServer.Logins"/> the account.
	/// </summary>
	public bool AcceptsLoginOptions { get; init; }

	/// <summary>
	/// How long the server waits between the device closing its shell and sending the channel EOF and close. A real network operating
	/// system needs a moment between echoing <c>exit</c> and closing the channel; zero reproduces a server that closes at the same instant
	/// the client disposes its stream (the SSH.NET dispose deadlock that the session close timeout bounds).
	/// </summary>
	public TimeSpan CloseDelay { get; init; } = TimeSpan.FromMilliseconds(100);

	/// <summary>
	/// How much simulated time the server lets a script run after each line to flush delayed chunks. The scripts run on a fake clock, so this costs no
	/// real time, but it also spends the transcript's fake-time fuse: keep it small unless a script needs a long simulated delay (a PAN-OS commit).
	/// </summary>
	public TimeSpan DelayedOutputWindow { get; init; } = TimeSpan.FromSeconds(2);

	/// <summary>
	/// A predicate that selects the lines the server swallows without answering, to keep a command "running" for as long as the client waits
	/// (cancellation and timeout tests). <see langword="null"/> forwards every line to the device.
	/// </summary>
	/// <remarks>
	/// The predicate receives each line exactly as the device would (with its <c>\n</c> terminator; a CR or CRLF the client typed is normalized to <c>\n</c>), so compare with
	/// <c>StartsWith</c>, or trim the terminator first. <see cref="ScriptedSshServer.StalledLines"/> lists the swallowed lines without it. It is called on the pump task of the
	/// shell, one line at a time, so it may block (a test can hold a command there) and it may keep state: a predicate that returns <see langword="true"/> for every line once a
	/// command was seen models a shell that is busy and does not even answer the Enter key of a logout.
	/// </remarks>
	public Func<string, bool>? Stall { get; init; }

	/// <summary>
	/// Whether the server echoes a stalled line back (like a terminal that echoes what is typed) before it falls silent. <see langword="true"/> models a long-running
	/// command; <see langword="false"/> models a device that never responds at all, which the client only notices when its command-echo wait runs out.
	/// </summary>
	public bool EchoStalledLines { get; init; } = true;

	/// <summary>
	/// How many channels one connection may carry at once, shell included; <see langword="null"/> for no limit. A device of the Cisco IOS family accepts one: it refuses a further channel (the exec of an SCP
	/// transfer) on a connection that already carries a shell. The refusal is the failure of the request, as FxSsh answers a request the application does not agree to.
	/// </summary>
	public int? MaxChannelsPerConnection { get; init; }

	/// <summary>
	/// A failure the server injects, in text of its own (the description of a disconnect message, an SCP error line), to prove that no text a device sends reaches an exception
	/// or a log entry of the client. <see langword="null"/> injects nothing.
	/// </summary>
	public ScriptedFault? Fault { get; init; }
}
