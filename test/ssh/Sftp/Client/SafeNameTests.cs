// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client.Tests;

/// <summary>
/// Which names a server sends can be a part of a local path, on Windows and elsewhere. The rules of Windows are tested on
/// every system.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SafeNameTests
{
	[Theory]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("")]
	[InlineData("a/b")]
	[InlineData("a\\b")]
	[InlineData("a\0b")]
	[InlineData("C:x")]
	[Trait("Case", "TC-SFTPSRV-038")]
	public void Name_ThatIsNoSinglePart_IsRefusedEverywhere(string name)
	{
		Assert.False(SshSftpLocalPaths.IsSafeName(name, windows: false));
		Assert.False(SshSftpLocalPaths.IsSafeName(name, windows: true));
	}

	[Theory]
	[InlineData("CON")]
	[InlineData("con.txt")]
	[InlineData("Prn")]
	[InlineData("aux.tar.gz")]
	[InlineData("NUL .txt")]
	[InlineData("COM1")]
	[InlineData("com0")]
	[InlineData("LPT9")]
	[InlineData("LPT0")]
	[InlineData("COM\u00b9")]
	[InlineData("LPT\u00b3")]
	[InlineData("CONIN$")]
	[InlineData("conout$")]
	[InlineData("a.")]
	[InlineData("a ")]
	[InlineData("...")]
	[InlineData("ab:c")]
	[InlineData("a<b")]
	[InlineData("a>b")]
	[InlineData("a\"b")]
	[InlineData("a|b")]
	[InlineData("a?b")]
	[InlineData("a*b")]
	[InlineData("a\u0001b")]
	[InlineData("a\u001fb")]
	[Trait("Case", "TC-SFTPSRV-038")]
	public void Name_ThatWindowsReserves_IsRefusedThereOnly(string name)
	{
		Assert.False(SshSftpLocalPaths.IsSafeName(name, windows: true));
		Assert.True(SshSftpLocalPaths.IsSafeName(name, windows: false));
	}

	[Theory]
	[InlineData("a")]
	[InlineData(".hidden")]
	[InlineData("a.b")]
	[InlineData("con1")]
	[InlineData("COM10")]
	[InlineData("console.log")]
	[InlineData(" a")]
	[Trait("Case", "TC-SFTPSRV-037")]
	public void OrdinaryName_IsTakenEverywhere(string name)
	{
		Assert.True(SshSftpLocalPaths.IsSafeName(name, windows: false));
		Assert.True(SshSftpLocalPaths.IsSafeName(name, windows: true));
	}

	// Windows counts the characters of a name, the others the bytes of its UTF-8 form.
	[Theory]
	[InlineData('a', 255, true, true)]
	[InlineData('a', 256, false, false)]
	[InlineData('\u00e9', 127, true, true)]
	[InlineData('\u00e9', 128, true, false)]
	[Trait("Case", "TC-SFTPSRV-038")]
	public void LongestName_IsCountedAsTheSystemCountsIt(char letter, int count, bool windows, bool others)
	{
		Assert.Equal(windows, SshSftpLocalPaths.IsSafeName(new string(letter, count), windows: true));
		Assert.Equal(others, SshSftpLocalPaths.IsSafeName(new string(letter, count), windows: false));
	}
}
