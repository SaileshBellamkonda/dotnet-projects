// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The image of the real Telnet server of the Telnet rows: Alpine with BusyBox <c>telnetd</c> serving a device-style login program on two ports (one that behaves, one that pauses between the echo of
/// the user name and the password prompt) and a raw shell on a third. Pure: the Dockerfile, the login program and the tag derived from both, so they are testable without Docker.
/// </summary>
/// <remarks>
/// <para>
/// What is real, and observed against this image rather than assumed: <c>telnetd</c> opens with <c>IAC DO ECHO</c>, <c>IAC DO NAWS</c>, <c>IAC WILL ECHO</c> and <c>IAC WILL SGA</c>, which the client's codec refuses;
/// a pseudo-terminal sits behind every connection, so line endings are the real <c>CR LF</c> (and the greeting is <c>CR CR LF</c>); the account has a real password hash in <c>/etc/shadow</c> that the login program
/// verifies; a failed login prints "Login incorrect" and asks for the user name again. The shell is <c>dash</c> and not BusyBox <c>ash</c> because <c>ash</c> asks the terminal for the cursor position
/// (<c>ESC [ 6 n</c>) after every prompt, which a real network device never does and which would hide the prompt from a driver that does not strip escape sequences. The prompt is <c>router# </c>, which both
/// Telnet prompt patterns of the Cisco drivers (<c>#</c> and <c>&gt;</c>) accept; the empty <c>/etc/motd</c> and the missing <c>/etc/securetty</c> keep <c>root</c> and the banner out of the way.
/// </para>
/// <para>
/// The login program is <see cref="LoginScript"/> and not BusyBox <c>/bin/login</c> (or util-linux <c>login</c>) on purpose: both of those echo the user name in the kernel, apart from the prompt that follows, which
/// a client that reads whatever has arrived sees as two chunks (the pseudo-terminal even splits a line from the text after it when a program prints both in one write). Against them
/// a client that sends an Enter after every chunk it does not recognize fails a correct login, because the Enter lands in the password prompt as an empty password. <c>DialogLoginAsync</c> reads on past the echo, and the row on <see cref="GAPPED_PORT"/>
/// proves it against the deterministic form of that race; this image is the device-like server every other row needs to be deterministic.
/// </para>
/// <para>
/// No password is baked into the image: the test sets one at run time (<c>chpasswd</c>), so the image holds no credential and a leftover image is harmless. The image is tagged with a hash of its own
/// build context and kept between runs, so it is built once per change (building needs the network for <c>apk add</c>) and reused afterwards.
/// </para>
/// </remarks>
internal static class TelnetLabImage
{
	/// <summary>The port of the <c>telnetd</c> that runs the device-style login.</summary>
	internal const int LOGIN_PORT = 2323;

	/// <summary>The port of the <c>telnetd</c> that serves a raw shell with no login.</summary>
	internal const int RAW_PORT = 2324;

	/// <summary>The port of the <c>telnetd</c> whose login pauses between the echo of the user name and the password prompt.</summary>
	internal const int GAPPED_PORT = 2325;

	/// <summary>The pause (seconds) of the login on <see cref="GAPPED_PORT"/>.</summary>
	internal const string GAP_SECONDS = "1.5";

	/// <summary>The account of the login.</summary>
	internal const string USER = "nt";

	/// <summary>The prompt both shells print (without its trailing space).</summary>
	internal const string PROMPT = "router#";

	/// <summary>The file name of the login program in the build context and in the image.</summary>
	internal const string LOGIN_FILE = "nt-login";

	/// <summary>Gets the Dockerfile, with line feeds, of the image.</summary>
	internal static string Dockerfile { get; } = $$"""
		# Real Telnet server of the NetTiller tests: BusyBox telnetd + a device-style login + dash. No credential is baked in; the test sets the password at run time.
		FROM alpine:3.20
		RUN apk add --no-cache busybox-extras dash \
			&& adduser -D -s /usr/bin/dash {{USER}} \
			&& rm -f /etc/securetty /etc/motd \
			&& : > /etc/motd \
			&& printf 'PS1="{{PROMPT}} "\nexport PS1\n' > /etc/profile.d/nt.sh
		COPY {{LOGIN_FILE}} /usr/local/bin/{{LOGIN_FILE}}
		RUN chmod 755 /usr/local/bin/{{LOGIN_FILE}}
		EXPOSE {{LOGIN_PORT}} {{RAW_PORT}} {{GAPPED_PORT}}
		CMD ["sh", "-c", "telnetd -F -p {{LOGIN_PORT}} -l /usr/local/bin/{{LOGIN_FILE}} & NT_LOGIN_GAP={{GAP_SECONDS}} telnetd -F -p {{GAPPED_PORT}} -l /usr/local/bin/{{LOGIN_FILE}} & ENV=/etc/profile.d/nt.sh exec telnetd -F -p {{RAW_PORT}} -l /usr/bin/dash"]

		""".ReplaceLineEndings("\n");

	/// <summary>Gets the login program, with line feeds (a carriage return in a shell script breaks its first line).</summary>
	internal static string LoginScript { get; } = """
		#!/bin/sh
		# nt-login: the login program of the Telnet tests. The terminal echo is off from the start, so nothing the client types is echoed (the user name is not shown again: BusyBox and
		# util-linux login echo it in the kernel and print "Password:" a moment later, and the pseudo-terminal even splits a line from the text after it, which a client that reads whatever
		# has arrived sees as two chunks), blank lines typed before the user name (the nudge of a client that read a banner without a prompt) are ignored, and a password is never read
		# from the terminal before its prompt has been printed. NT_LOGIN_GAP, when set, is a pause (seconds) between an echo of the user name and the password prompt: the one place where
		# this program shows the user name, to reproduce the chunking that the real login programs have by accident.
		host=$(hostname)
		stty -echo
		attempts=0
		while [ "$attempts" -lt 3 ]; do
			printf '%s login: ' "$host"
			user=
			while [ -z "$user" ]; do
				read -r user || exit 0
			done
			if [ -n "$NT_LOGIN_GAP" ]; then
				printf '%s\n' "$user"
				sleep "$NT_LOGIN_GAP"
				printf 'Password: '
			else
				printf 'Password: '
			fi
			read -r pass || exit 0
			hash=$(awk -F: -v u="$user" '$1 == u { print $2 }' /etc/shadow)
			case "$hash" in
				'$6$'*)
					salt=$(printf '%s' "$hash" | cut -d'$' -f3)
					calc=$(mkpasswd -m sha512 -S "$salt" "$pass")
					if [ "$calc" = "$hash" ]; then
						stty echo
						exec login -f "$user"
					fi
					;;
			esac
			sleep 1
			printf '\nLogin incorrect\n\n'
			attempts=$((attempts + 1))
		done

		""".ReplaceLineEndings("\n");

	/// <summary>Gets the tag of the image: a hash of its build context, so a changed Dockerfile or login program is a new image and an unchanged one is reused.</summary>
	internal static string Tag { get; } = "nt-it-telnet:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Dockerfile + "\0" + LoginScript)))[..12];
}
