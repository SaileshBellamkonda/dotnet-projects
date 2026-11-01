// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// The devices that the detection tests talk to, by name: a plain Linux host and the four platforms that the tests detect, each with and without the greeting it prints at login.
/// </summary>
/// <remarks>
/// <para>
/// Every text is taken from the tests of the vendor packages (the scripted shells and the data tests of Linux, FRRouting, VyOS and SR Linux), written out here as a literal so that a change of a vendor test is not a change of this one. A command that a device does not know
/// gets the reply that the platform prints for an unknown command: the shell of a plain Linux host says that the command is not found, the routing shell of FRRouting echoes the typed line after <c>% Unknown command:</c>, and the CLI of SR Linux prints a parsing error.
/// </para>
/// <para>
/// The VyOS shell is the one device that answers both commands: it is a Linux shell that prints the kernel line, and it has the <c>show version</c> command of the router platform. FRRouting and SR Linux do not print a kernel line to <c>uname -a</c>.
/// </para>
/// <para>
/// The devices <c>vyos-greeting-only</c> and <c>frr-greeting-only</c> print the greeting and reject <c>show version</c>, as rows of the data tests of the vendor packages do, so the greeting is the only evidence of the platform.
/// </para>
/// <para>
/// <b>Constructed devices.</b> The names that start with <c>constructed-</c> are no capture of any device: each is put together from texts of the vendor tests for one purpose. <c>constructed-two-greetings</c> has the greeting of VyOS followed by the greeting of FRRouting in its login text,
/// the one way to make two platforms score the same accuracy, so that the order of equal candidates can be seen. <c>constructed-srl-greeting-only</c> prints the greeting of SR Linux and rejects <c>show version</c> with a parse error (the data tests of the Nokia package have no such row; the
/// token of the error is adapted from their capture). <c>constructed-error-uname</c> answers <c>uname -a</c> with a kernel line and an error line in one reply, to show that a reply that reads as an error scores nothing. The three <c>constructed-decoy-</c> devices print the name of a platform where
/// its fingerprint must not take it (the texts are rows of the data tests of the vendor packages): the word <c>Linux</c> inside a sentence, <c>FRRouting</c> and <c>VyOS</c> after blanks or inside a sentence.
/// </para>
/// </remarks>
internal static class ShellDevices
{
	// The prompt of a Linux shell (a plain host and a VyOS router log in to the same kind of shell), of the routing shell of FRRouting, and of the two-line prompt of the CLI of SR Linux.
	private const string LINUX_PROMPT = "\r\nuser@host:~$ ";

	private const string FRR_PROMPT = "\r\nn1# ";

	private const string SRL_PROMPT = "\r\n--{ running }--[  ]--\r\nA:admin@n1# ";

	private const string LINUX_KERNEL = "Linux host 6.8.0-generic #1 SMP x86_64 GNU/Linux";

	private const string VYOS_KERNEL = "Linux vyos 6.6.31-amd64-vyos #1 SMP PREEMPT_DYNAMIC Fri May 31 2024 x86_64 GNU/Linux";

	private const string LINUX_NO_SHOW = "bash: show: command not found";

	private const string VYOS_GREETING = "Welcome to VyOS!\r\n";

	private const string VYOS_VERSION = "Version:          VyOS 1.4.0\nRelease train:    sagitta";

	private const string VYOS_NO_VERSION = "% Unknown command";

	private const string NO_UNAME = "bash: uname: command not found";

	private const string ERROR_UNAME = LINUX_KERNEL + "\r\n" + NO_UNAME;

	private const string DECOY_LINUX_UNAME = "The Linux host 6.8.0";

	private const string DECOY_FRR_GREETING = "Welcome to a router that runs something other than FRRouting.\r\n";

	private const string DECOY_FRR_VERSION = "  FRRouting 10.7.1_git";

	private const string DECOY_VYOS_GREETING = "Welcome to a router that runs something other than VyOS.\r\n";

	private const string DECOY_VYOS_VERSION = "  Version:          VyOS 1.4.0";

	// The login text of the container image of FRRouting: the image banner (which holds a greater-than sign), the complaint about the missing vtysh.conf, and the greeting of the routing shell.
	private const string FRR_GREETING =
		"\r\n"
		+ "  FRRouting -- containerlab image\r\n"
		+ "\r\n"
		+ "  ssh root@<node>       a Linux shell\r\n"
		+ "  ssh admin@<node>      vtysh, the routing CLI\r\n"
		+ "  docker logs <node>    FRR's log, when frr.conf\r\n"
		+ "                        has \"log stdout\"\r\n"
		+ "\r\n"
		+ "% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.\r\n"
		+ "Configuration file[/etc/frr/frr.conf] processing failure: 11\r\n"
		+ "\r\n"
		+ "Hello, this is FRRouting (version 10.7.1_git).\r\n"
		+ "Copyright 1996-2005 Kunihiro Ishiguro, et al.\r\n"
		+ "\r\n";

	private const string FRR_VERSION = "FRRouting 10.7.1_git (n1) on Linux(6.8.0-generic).\r\nCopyright 1996-2005 Kunihiro Ishiguro, et al.";

	private const string FRR_UNAME = "% Unknown command: uname -a";

	private const string FRR_NO_VERSION = "% Unknown command: show version";

	private const string SRL_GREETING = "Last login: Sun Oct 25 04:43:32 2026 from 192.0.2.1\r\n\r\nWelcome to the Nokia SR Linux CLI.\r\n\r\n";

	private const string SRL_VERSION = "-------------------------------------------------------------------------------\r\nHostname             : n1\r\nChassis Type         : 7220 IXR-D2L\r\nOS                   : SR Linux\r\nSoftware Version     : v26.7.2\r\n-------------------------------------------------------------------------------";

	private const string SRL_UNAME = "Parsing error: Unknown token 'uname'. Options are ['!', '#', '..', '/', 'acl', 'back', 'bash', 'bfd']";

	private const string SRL_NO_VERSION = "Parsing error: Unknown token 'version'. Options are ['!', '#', '..', '/', 'acl', 'back', 'bash', 'bfd']";

	/// <summary>Gets a device by name.</summary>
	/// <param name="name">One of <c>linux</c> (a plain Linux host), <c>vyos</c>, <c>frr</c> and <c>srl</c> (the three router platforms, without a greeting at login), <c>vyos-greeting</c>, <c>frr-greeting</c> and <c>srl-greeting</c> (the same devices with the greeting printed at login), <c>vyos-greeting-only</c> and <c>frr-greeting-only</c> (the greeting, and a rejected <c>show version</c>), and the constructed devices <c>constructed-srl-greeting-only</c>, <c>constructed-two-greetings</c>, <c>constructed-error-uname</c>, <c>constructed-decoy-linux</c>, <c>constructed-decoy-frr</c> and <c>constructed-decoy-vyos</c>.</param>
	/// <returns>The device.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="name"/> names no device.</exception>
	internal static ShellDevice Named(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		return name switch
		{
			"linux" => new ShellDevice(string.Empty, LINUX_PROMPT, LINUX_KERNEL, LINUX_NO_SHOW),
			"vyos" => new ShellDevice(string.Empty, LINUX_PROMPT, VYOS_KERNEL, VYOS_VERSION),
			"vyos-greeting" => new ShellDevice(VYOS_GREETING, LINUX_PROMPT, VYOS_KERNEL, VYOS_VERSION),
			"frr" => new ShellDevice(string.Empty, FRR_PROMPT, FRR_UNAME, FRR_VERSION),
			"frr-greeting" => new ShellDevice(FRR_GREETING, FRR_PROMPT, FRR_UNAME, FRR_VERSION),
			"srl" => new ShellDevice(string.Empty, SRL_PROMPT, SRL_UNAME, SRL_VERSION),
			"srl-greeting" => new ShellDevice(SRL_GREETING, SRL_PROMPT, SRL_UNAME, SRL_VERSION),
			"vyos-greeting-only" => new ShellDevice(VYOS_GREETING, LINUX_PROMPT, VYOS_KERNEL, VYOS_NO_VERSION),
			"frr-greeting-only" => new ShellDevice(FRR_GREETING, FRR_PROMPT, FRR_UNAME, FRR_NO_VERSION),
			"constructed-srl-greeting-only" => new ShellDevice(SRL_GREETING, SRL_PROMPT, SRL_UNAME, SRL_NO_VERSION),
			"constructed-two-greetings" => new ShellDevice(VYOS_GREETING + FRR_GREETING, FRR_PROMPT, FRR_UNAME, FRR_NO_VERSION),
			"constructed-error-uname" => new ShellDevice(string.Empty, LINUX_PROMPT, ERROR_UNAME, LINUX_NO_SHOW),
			"constructed-decoy-linux" => new ShellDevice(string.Empty, LINUX_PROMPT, DECOY_LINUX_UNAME, LINUX_NO_SHOW),
			"constructed-decoy-frr" => new ShellDevice(DECOY_FRR_GREETING, FRR_PROMPT, FRR_UNAME, DECOY_FRR_VERSION),
			"constructed-decoy-vyos" => new ShellDevice(DECOY_VYOS_GREETING, LINUX_PROMPT, NO_UNAME, DECOY_VYOS_VERSION),
			_ => throw new ArgumentOutOfRangeException(nameof(name), name, "No device of this name."),
		};
	}
}
