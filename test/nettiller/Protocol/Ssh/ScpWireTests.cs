// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The text of the SCP protocol: the quoting of the path in the command, the header lines and their limits.
/// </summary>
public sealed class ScpWireTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("/var/tmp/backup.tgz")]
	[InlineData("flash:/image.bin")]
	[InlineData("/srv/a_b-c.d,e+f=g@h%i/j")]
	public void QuotePath_WithSafeCharacters_LeavesThePathAlone(string path) => Assert.Equal(path, ScpWire.QuotePath(path));

	[Theory]
	[InlineData("/tmp/it's here", "'/tmp/it'\\''s here'")]
	[InlineData("/tmp/a b", "'/tmp/a b'")]
	[InlineData("/tmp/$(reboot)", "'/tmp/$(reboot)'")]
	[InlineData("/tmp/a;b", "'/tmp/a;b'")]
	[InlineData("/tmp/a\"b", "'/tmp/a\"b'")]
	[InlineData("/tmp/ünï.bin", "'/tmp/ünï.bin'")]
	[InlineData("/tmp/'", "'/tmp/'\\'''")]
	public void QuotePath_WithOtherCharacters_UsesSingleQuotes(string path, string expected) => Assert.Equal(expected, ScpWire.QuotePath(path));

	[Theory]
	[InlineData("")]
	[InlineData("-r")]
	[InlineData("-o ProxyCommand=x")]
	[InlineData("/tmp/line\nbreak")]
	[InlineData("/tmp/carriage\rreturn")]
	[InlineData("/tmp/nul\0byte")]
	[InlineData("/tmp/tab\tbed")]
	public void QuotePath_WithAPathThatCannotBeQuoted_ThrowsAFixedMessage(string path)
	{
		DeviceFileTransferException exception = Assert.Throws<DeviceFileTransferException>(() => ScpWire.QuotePath(path));

		Assert.DoesNotContain("tmp", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("ProxyCommand", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void QuotePath_WithAPathBeyondTheLimit_Throws()
	{
		_ = Assert.Throws<DeviceFileTransferException>(() => ScpWire.QuotePath("/" + new string('a', ScpWire.MAX_PATH_LENGTH)));
		Assert.Equal(ScpWire.MAX_PATH_LENGTH, ScpWire.QuotePath("/" + new string('a', ScpWire.MAX_PATH_LENGTH - 1)).Length);
	}

	[Fact]
	public void Commands_PutTheOptionBeforeTheQuotedPath()
	{
		Assert.Equal("scp -t /var/tmp/a.bin", ScpWire.ReceiveCommand("/var/tmp/a.bin"));
		Assert.Equal("scp -f '/var/tmp/a b.bin'", ScpWire.SendCommand("/var/tmp/a b.bin"));
	}

	/// <summary>
	/// Verifies with a real shell that a quoted path is read back as exactly one word with the original text, for every character that is special to a shell. The test is skipped where there is no <c>/bin/sh</c>.
	/// </summary>
	[Theory]
	[InlineData("/tmp/it's here")]
	[InlineData("/tmp/$(echo pwned)")]
	[InlineData("/tmp/`echo pwned`")]
	[InlineData("/tmp/a;echo pwned")]
	[InlineData("/tmp/a b\\c")]
	[InlineData("/tmp/*?[x]")]
	[InlineData("/tmp/~root")]
	[InlineData("/tmp/!x")]
	[InlineData("/tmp/a&b|c>d<e")]
	[InlineData("/tmp/\"q\"")]
	[InlineData("/tmp/'''")]
	public async Task QuotePath_IsReadBackAsOneWordByARealShell(string path)
	{
		Assert.SkipUnless(File.Exists("/bin/sh"), "There is no /bin/sh.");
		ProcessStartInfo start = new("/bin/sh") { RedirectStandardOutput = true, UseShellExecute = false };
		start.ArgumentList.Add("-c");
		start.ArgumentList.Add("printf '%s' " + ScpWire.QuotePath(path));
		using Process shell = Process.Start(start)!;

		string output = await shell.StandardOutput.ReadToEndAsync(Ct);
		await shell.WaitForExitAsync(Ct);

		Assert.Equal(path, output);
		Assert.Equal(0, shell.ExitCode);
	}

	[Theory]
	[InlineData(0x1A4, 5L, "/var/tmp/backup.tgz", "C0644 5 backup.tgz\n")]
	[InlineData(0x180, 0L, "/var/tmp/.nettiller-t0k.part/upload", "C0600 0 upload\n")]
	[InlineData(0x1FF, 1234567890123L, "flash:/image.bin", "C0777 1234567890123 image.bin\n")]
	[InlineData(0xFFF, 1L, "x", "C0777 1 x\n")]
	[InlineData(0x1A4, 7L, "/dir/with space.bin", "C0644 7 with space.bin\n")]
	public void FormatFileHeader_WritesModeSizeAndName(int mode, long size, string path, string expected) =>
		Assert.Equal(expected, Encoding.UTF8.GetString(ScpWire.FormatFileHeader((UnixFileMode)mode, size, path)));

	[Theory]
	[InlineData("/var/tmp/", "upload")]
	[InlineData("/var/tmp/..", "upload")]
	[InlineData("flash:", "upload")]
	[InlineData("/a/b/c.txt", "c.txt")]
	[InlineData("name-only", "name-only")]
	public void NameOf_TakesTheLastSegment(string path, string expected) => Assert.Equal(expected, ScpWire.NameOf(path));

	[Theory]
	[InlineData("0644 5 name", 5L)]
	[InlineData("644 5 name", 5L)]
	[InlineData("0755 0 a b c", 0L)]
	[InlineData("0644 9223372036854775807 big", long.MaxValue)]
	public void TryParseFileHeader_WithAValidLine_ReturnsTheSize(string line, long expected)
	{
		Assert.True(ScpWire.TryParseFileHeader(Encoding.UTF8.GetBytes(line), out long size));
		Assert.Equal(expected, size);
	}

	[Theory]
	[InlineData("")]
	[InlineData("0644")]
	[InlineData("0644 5")]
	[InlineData("0644 5 ")]
	[InlineData("0644  name")]
	[InlineData("0844 5 name")]
	[InlineData("06444 5 name")]
	[InlineData("64 5 name")]
	[InlineData("0644 -5 name")]
	[InlineData("0644 +5 name")]
	[InlineData("0644 5x name")]
	[InlineData("0644 0x5 name")]
	[InlineData("0644 9223372036854775808 name")]
	[InlineData("0644 99999999999999999999 name")]
	[InlineData("0644 ٣ name")]
	public void TryParseFileHeader_WithAnInvalidLine_ReturnsFalse(string line) => Assert.False(ScpWire.TryParseFileHeader(Encoding.UTF8.GetBytes(line), out _));

	[Theory]
	[InlineData("1700000000 0 1700000000 0", true)]
	[InlineData("0 0 0 0", true)]
	[InlineData("1 2 3", false)]
	[InlineData("1 2 3 4 5", false)]
	[InlineData("1  2 3 4", false)]
	[InlineData("1 2 3 x", false)]
	[InlineData("1 2 3 4 ", false)]
	[InlineData("", false)]
	public void IsTimeLine_RequiresFourNumbers(string line, bool expected) => Assert.Equal(expected, ScpWire.IsTimeLine(Encoding.UTF8.GetBytes(line)));
}
