// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The texts the tests of the expired-password markers feed to a session and to the patterns themselves: what devices print when they ask for a new password, and what they print that merely sounds like it.
/// </summary>
internal static class ExpiredPasswordSamples
{
	/// <summary>The output of a server that runs the program that changes a password in place of the shell, as a client received it (three chunks; see <see cref="LabChunks"/>).</summary>
	public const string LAB_OUTPUT =
		"Welcome to the server\r\nWARNING: Your password has expired.\r\nYou must change your password now and log in again!\r\nChanging password for nt.\r\nCurrent password: ";

	/// <summary>Gets the lab output in the three chunks and with the delays with which a live server delivered it.</summary>
	/// <value>The greeting at once, the warning 6 ms later, the output of the program 78 ms after the start.</value>
	public static IReadOnlyList<ScriptChunk> LabChunks { get; } =
	[
		new("Welcome to the server\r\n"),
		new("WARNING: Your password has expired.\r\nYou must change your password now and log in again!\r\n", TimeSpan.FromMilliseconds(6)),
		new("Changing password for nt.\r\nCurrent password: ", TimeSpan.FromMilliseconds(78)),
	];

	private static readonly (int Marker, string Text)[] _byMarker =
	[
		(0, "(current) UNIX password: "),
		(0, "Current password: "),
		(0, "Old password: "),
		(0, "Enter your current password: "),
		(0, "Welcome\r\nnt's Old Password: "),
		(1, "New password: "),
		(1, "Enter new UNIX password: "),
		(1, "Retype new password: "),
		(1, "Re-enter new password: "),
		(1, "Confirm password: "),
		(2, "Changing password for nt.\r\nPassword: "),
		(2, "Changing password for user nt.\r\nEnter login(LDAP) password: "),
		(3, "Your password has expired.\r\nPassword: "),
		(3, "You are required to change your password immediately (administrator enforced)\r\nEnter login password: "),
		(3, "You must change your password now and log in again!\r\nPassword: "),
		(3, "Password change required.\r\nPassword: "),
		(3, "Welcome\r\nPassword expired\r\nLast changed: never\r\nPassword: "),
		(4, "Change your password (Ctrl-C to skip)\r\n\r\r\rnew password> \rnew password> "),
		(4, "Change your password (Ctrl-C to skip)\nnew password> "),
	];

	/// <summary>Gets the position in <see cref="ExpiredPasswordMarkers.Patterns"/> of every marker that has a sample.</summary>
	/// <value>The positions, with repeats for the markers that have more than one sample.</value>
	public static IReadOnlyList<int> CoveredMarkers { get; } = [.. _byMarker.Select(static row => row.Marker)];

	/// <summary>Gets texts that end in the question of a program that changes a password, with the number of the only marker that matches each.</summary>
	/// <value>At least one text per marker of <see cref="ExpiredPasswordMarkers.Patterns"/>; the number is the position of the marker in the list.</value>
	public static TheoryData<int, string> ByMarker { get; } = Rows();

	/// <summary>Gets the same texts without the number of their marker, for tests that open a session over them.</summary>
	/// <value>Every text of <see cref="ByMarker"/>.</value>
	public static TheoryData<string> Texts { get; } = [.. _byMarker.Select(static row => row.Text)];

	/// <summary>Gets texts that must not be taken for the question of an expired password: a banner followed by a prompt, a statement with no question, a heading, and the questions of a login and of <c>sudo</c>.</summary>
	/// <value>Texts that no marker matches.</value>
	public static TheoryData<string> NotQuestions { get; } =
	[
		"nettiller@linux01:~$ ",
		"Your password has expired. You must change your password now.\r\nnettiller@linux01:~$ ",
		"Changing password for nt.\r\nNew password requirements:\r\nnettiller@linux01:~$ ",
		"Your password will expire in 3 days.\r\nnettiller@linux01:~$ ",
		"Your password has expired.\r\n",
		"Changing password for nt.\r\n",
		"You are required to change your password immediately.\r\nLast login: Mon Jan  5 10:00:00 2026\r\n",
		"New password requirements:\r\n",
		"Enter the current password policy:\r\n",
		"Password: ",
		"[sudo] password for nt: ",
		"Current account: nt\r\n",
		"Change your password (Ctrl-C to skip)\r\n[admin@CHR] > ",
		"new password> ",
	];

	private static TheoryData<int, string> Rows()
	{
		TheoryData<int, string> data = [];
		foreach ((int marker, string text) in _byMarker)
		{
			data.Add(marker, text);
		}

		return data;
	}
}
