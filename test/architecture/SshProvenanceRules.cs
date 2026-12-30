// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The scan of the SSH projects for names of other SSH or cryptography implementations and for copyright notices of
/// others.
/// </summary>
/// <remarks>
/// <para>
/// The libraries are written from specifications. This scan catches only the obvious: it cannot tell whether code was
/// copied, and a clean result is no evidence that it was not.
/// </para>
/// <para>
/// A name is matched as a whole word, so an identifier such as <c>OpenSshSessionAsync</c> passes, and a name after
/// <c>@</c> is part of a protocol name (<c>name@domain</c>). Test-project interop files (a path with <c>Interop</c> in a
/// folder or file name below <c>test/</c>) and vendored vector data (below a <c>Vectors</c> folder of a test project, C#
/// apart) are not scanned. The notice of the IETF Trust or the Internet Society on code taken from an RFC is accepted.
/// The names that the product-name scan already bans in <c>src/</c> and <c>test/</c> are not repeated here.
/// </para>
/// <para>
/// The line format of the text <c>authorized_keys</c> file has no specification, so the file that reads it cites the
/// published manual page, whose address holds a name. That address, in that file only, is accepted.
/// </para>
/// <para>
/// A consumer can plug <c>BouncyCastle.Cryptography</c> into the libraries, so samples, tests, Markdown and XML
/// documentation lines may name <c>BouncyCastle</c>, and so may every file of the project that plugs it in
/// (<see cref="SshProductRules.BOUNCYCASTLE_FOLDER"/>). Code and ordinary comments elsewhere may not.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
internal static partial class SshProvenanceRules
{
	/// <summary>The file that may cite <see cref="KEY_LINE_PAGE"/>.</summary>
	public const string KEY_LINE_READER = "src/ssh/Protocol/Keys/SshTextAuthorizedKeys.cs";

	/// <summary>The manual page the line format of the text key file is taken from.</summary>
	public const string KEY_LINE_PAGE = "https://manpages.debian.org/bookworm/openssh-server/sshd.8.en.html";

	/// <summary>The folders of the SSH projects, their tests and their samples.</summary>
	public static readonly ImmutableArray<string> ScannedFolders =
		[SshRepositoryFiles.SOURCE_FOLDER, SshRepositoryFiles.TEST_FOLDER, "src/apps/Cli/Ssh", "test/apps/Cli/Ssh", "samples/Ssh"];

	/// <summary>
	/// Finds the names and notices of a file.
	/// </summary>
	/// <param name="path">The repository-relative path, with forward slashes.</param>
	/// <param name="text">The text of the file, comments and strings included.</param>
	/// <returns>One finding per offending line.</returns>
	public static IReadOnlyList<SourceViolation> Find(string path, string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentNullException.ThrowIfNull(text);

		if (IsExcepted(path))
		{
			return [];
		}

		bool rfcNotice = text.Contains("IETF Trust", StringComparison.Ordinal) || text.Contains("Internet Society", StringComparison.Ordinal);
		List<SourceViolation> violations = [];
		int number = 0;

		foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
		{
			number++;

			string named = path == KEY_LINE_READER ? line.Replace(KEY_LINE_PAGE, string.Empty, StringComparison.Ordinal) : line;

			if (ImplementationPattern().Match(named) is { Success: true } name)
			{
				violations.Add(new SourceViolation(path, number, "implementation", $"'{name.Value}' names another implementation"));
			}
			else if (PlugInPattern().Match(line) is { Success: true } plugIn && !MayNamePlugIn(path, line))
			{
				violations.Add(new SourceViolation(path, number, "implementation", $"'{plugIn.Value}' may be named only by samples, tests and documentation"));
			}
			else if ((CopyrightPattern().IsMatch(line) && !AcceptedHolderPattern().IsMatch(line))
				|| LicensePattern().IsMatch(line)
				|| (!rfcNotice && line.Contains("Redistribution and use in source and binary forms", StringComparison.OrdinalIgnoreCase)))
			{
				violations.Add(new SourceViolation(path, number, "notice", $"'{line.Trim()}' is the notice of somebody else"));
			}
		}

		return violations;
	}

	private static bool MayNamePlugIn(string path, string line) =>
		path.StartsWith("samples/", StringComparison.Ordinal)
		|| path.StartsWith("test/", StringComparison.Ordinal)
		|| path.StartsWith(SshProductRules.BOUNCYCASTLE_FOLDER, StringComparison.Ordinal)
		|| path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
		|| (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && line.TrimStart().StartsWith("///", StringComparison.Ordinal));

	private static bool IsExcepted(string path) =>
		path.StartsWith("test/", StringComparison.Ordinal)
		&& (path.Contains("Interop", StringComparison.Ordinal)
			|| (path.Contains("/Vectors/", StringComparison.Ordinal) && !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)));

	[GeneratedRegex(
		@"(?<![A-Za-z0-9@])(?:OpenSSH|SSH\.NET|SshNet|Renci|libssh2?|PuTTY|AsyncSSH|Dropbear|JSch|sshj|Tmds\.Ssh|FxSsh|Rebex|Chilkat|WinSCP|Tectia|wolfSSH|russh|thrussh|Bitvise|SecureBlackbox|libsodium|Apache (?:MINA|SSHD))(?![A-Za-z0-9])|x/crypto/",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex ImplementationPattern();

	[GeneratedRegex(@"(?<![A-Za-z0-9@])BouncyCastle(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex PlugInPattern();

	[GeneratedRegex(@"copyright\s*(?:\(c\)|©|\d{4})|©\s*\d{4}|\(c\)\s*\d{4}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex CopyrightPattern();

	[GeneratedRegex("Sailesh Bellamkonda|IETF Trust|Internet Society", RegexOptions.CultureInvariant)]
	private static partial Regex AcceptedHolderPattern();

	[GeneratedRegex(
		"SPDX-(?:License-Identifier|FileCopyrightText)|Apache License|Apache Software Foundation|General Public License|Mozilla Public License|Permission is hereby granted",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex LicensePattern();
}
