// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// Verbatim transcripts of a real MikroTik RouterOS 7 CLI over SSH, the fixtures the <c>mikrotik_routeros</c> driver, its simulator and its classifier tests are written against.
/// </summary>
/// <remarks>
/// <para>
/// Provenance: image <c>evilfreelancer/docker-routeros:7.23.8</c> (RouterOS <c>7.23.8 (long-term)</c>, Cloud Hosted Router, free licence), digest <c>sha256:f8a8fd412668f5e995d239621caa98b70ba178d2fb0f6eb938fe977e97b166d9</c>, started with plain <c>docker run</c> and the SSH port published
/// (no KVM, no extra Docker flags), captured on 2026-10-31 through OpenSSH on a pseudo terminal (24 x 80 unless the member says otherwise; the <c>Sized</c> members use a 1000 x 511 <c>vt100</c> pty and a password-protected account) logged in as <c>admin</c> with the empty (or, for the <c>Sized</c> members, a lab password set through an SSH exec request first)
/// password, with the login options named in the members (<c>+ct</c> turns colours and terminal detection off, <c>200w500h</c> sets the terminal size). Each member is the byte stream that
/// arrived after one input line (or at login), with the line breaks and ESC sequences as the device sent them (the <c>ESC [ 9999 B</c> before each prompt is real). The ssh client's own
/// known-host warning is not part of any member.
/// </para>
/// <para>
/// Only the system id (<c>system-id</c> and the <c>system id =</c> export header line) is not verbatim: it is replaced by <c>XXXXXXXXXXX</c>. The empty-password lab login is the image default,
/// no credential of a real device is captured. RouterOS 6 could not be captured in the lab (its container image did not answer SSH through a published port), so there are no version 6 transcripts here.
/// </para>
/// </remarks>
internal static partial class MikroTikCaptures
{
	/// <summary>Banner, first interactive login of a fresh image (login <c>admin+ct</c>), ending at the licence question; the input line sent next was <c>n</c> and Enter.</summary>
	public static string FirstLoginBanner { get; } =
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\n" +
		"  MMM      MMM       KKK                          TTTTTTTTTTT      KKK\r\n" +
		"  MMMM    MMMM       KKK                          TTTTTTTTTTT      KKK\r\n" +
		"  MMM MMMM MMM  III  KKK  KKK  RRRRRR     OOOOOO      TTT     III  KKK  KKK\r\n" +
		"  MMM  MM  MMM  III  KKKKK     RRR  RRR  OOO  OOO     TTT     III  KKKKK\r\n" +
		"  MMM      MMM  III  KKK KKK   RRRRRR    OOO  OOO     TTT     III  KKK KKK\r\n" +
		"  MMM      MMM  III  KKK  KKK  RRR  RRR   OOOOOO      TTT     III  KKK  KKK\r\n" +
		"\n" +
		"  MikroTik RouterOS 7.23.8 (c) 1999-2026       https://www.mikrotik.com/\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"Do you want to see the software license? [Y/n]: ";

	/// <summary>Reply to the licence answer: the F1 hint, then the forced password-change prompt that the next input, Ctrl-C (<c>0x03</c>), skips.</summary>
	public static string FirstLoginAfterLicenceAnswer { get; } =
		"n\r\n" +
		"\n" +
		"Press F1 for help\r\n" +
		"\r\u001b[9999B\r\u001b[9999B\r\n" +
		"\r\n" +
		"\r\n" +
		"Change your password (Ctrl-C to skip)\r\n" +
		"\r\r\r\u001b[9999Bnew password> \rnew password> ";

	/// <summary>Reply to Ctrl-C at the password-change prompt: the first command prompt (login <c>admin+ct</c>).</summary>
	public static string FirstLoginAfterPasswordSkip { get; } =
		"\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>Tail of the login with the default terminal handling (login <c>admin</c>, 24 x 80 pty): after the Ctrl-C reply the prompt is drawn, padded, and drawn again.</summary>
	public static string LoginDefaultTerminalTail { get; } =
		"\rnew password> \r\n" +
		"\r\r\r\r\r[admin@CHR] >                                                                  \r[admin@CHR] > ";

	/// <summary>Reply to Ctrl-C at the password-change prompt on a later login (login <c>admin+ct</c>; the licence question is not asked again).</summary>
	public static string LoginAfterPasswordSkip { get; } =
		"\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";
}
