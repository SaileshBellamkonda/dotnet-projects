// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of <see cref="LinuxFileTransferCommandSet"/> against shell transcripts.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class LinuxFileCommandSetTests
{
	private static readonly byte[] _archive = Encoding.ASCII.GetBytes("archive bytes");

	private readonly ManualTimeProvider _time = new();

	private readonly LinuxFileTransferCommandSet _platform = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<DeviceSession> OpenAsync(ScriptedLinuxFileDevice device)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		return await TestSessions.OpenAsync("linux", transport, _time);
	}

	/// <summary>
	/// Verifies that the default file system is used without asking the device.
	/// </summary>
	[Fact]
	public async Task DetectFileSystemAsync_ReturnsTheDefaultWithoutCommands()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string fileSystem = await _platform.DetectFileSystemAsync(session, Ct);

		// Assert
		Assert.Equal("/var/tmp", fileSystem);
		Assert.Empty(device.Commands);
	}

	/// <summary>
	/// Verifies existence checks, including names that GNU <c>ls</c> prints quoted on a terminal (a space, a quote, a backslash, a dollar sign): the answer
	/// never depends on how a shell would display the name.
	/// </summary>
	[Theory]
	[InlineData("/var/tmp/backup.tgz", true)]
	[InlineData("/var/tmp/absent.tgz", false)]
	[InlineData("/var/tmp/it's a file.tgz", true)]
	[InlineData("/var/tmp/my file.bin", true)]
	[InlineData("/var/tmp/back\\slash.bin", true)]
	[InlineData("/var/tmp/$(reboot);x", true)]
	[InlineData("/var/tmp/-rf", true)]
	[InlineData("/var/tmp/trailing\\", true)]
	[InlineData("/var/tmp/two\\\\slashes", true)]
	[InlineData("/var/tmp/NETTILLER_EXISTS", false)]
	[InlineData("/var/tmp/NETTILLER_ABSENT", false)]
	public async Task FileExistsAsync_WithAPath_ReportsWhetherItExists(string path, bool expected)
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		device.Files["/var/tmp/backup.tgz"] = _archive;
		device.Files["/var/tmp/it's a file.tgz"] = _archive;
		device.Files["/var/tmp/my file.bin"] = _archive;
		device.Files["/var/tmp/back\\slash.bin"] = _archive;
		device.Files["/var/tmp/$(reboot);x"] = _archive;
		device.Files["/var/tmp/-rf"] = _archive;
		device.Files["/var/tmp/trailing\\"] = _archive;
		device.Files["/var/tmp/two\\\\slashes"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		bool exists = await _platform.FileExistsAsync(session, path, Ct);

		// Assert
		Assert.Equal(expected, exists);
	}

	/// <summary>
	/// Verifies that hostile paths reach the device only inside a single-quoted word.
	/// </summary>
	[Fact]
	public async Task FileExistsAsync_WithShellMetacharacters_SendsAQuotedWord()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act
		bool exists = await _platform.FileExistsAsync(session, "/var/tmp/$(reboot);x", Ct);

		// Assert: the script is a fixed word, the path is a separate quoted word that the shell never interprets, and no path is part of the script.
		Assert.False(exists);
		Assert.Equal(["""sh -c 'if test -e "$1" || test -h "$1"; then echo NETTILLER_""EXISTS; else echo NETTILLER_""ABSENT; fi' nettiller '/var/tmp/$(reboot);x'"""], device.Commands);
	}

	/// <summary>
	/// Verifies that a device that prints neither marker (a login shell that did not run the script) makes the check fail, with a fixed message, instead of answering "the file is missing":
	/// otherwise an upload without overwriting would replace an existing file.
	/// </summary>
	[Fact]
	public async Task FileExistsAsync_WhenNeitherMarkerIsPrinted_ThrowsInsteadOfReportingTheFileMissing()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { ScriptsFail = true };
		device.Files["/var/tmp/backup.tgz"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.FileExistsAsync(session, "/var/tmp/backup.tgz", Ct));

		// Assert
		Assert.Equal("The device did not report whether the file exists.", exception.Message);
		Assert.DoesNotContain("syntax error", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the marker is not spelled in the command, so that an echo of the command line (repainted, or not stripped) can never be mistaken for the answer.
	/// </summary>
	[Fact]
	public async Task FileExistsAsync_SendsACommandThatDoesNotSpellItsMarker()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act
		bool exists = await _platform.FileExistsAsync(session, "/var/tmp/absent.tgz", Ct);

		// Assert
		Assert.False(exists);
		string command = Assert.Single(device.Commands);
		Assert.DoesNotContain("NETTILLER_EXISTS", command, StringComparison.Ordinal);
		Assert.DoesNotContain("NETTILLER_ABSENT", command, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the file size and its failure when the file is missing.
	/// </summary>
	[Fact]
	public async Task GetFileSizeAsync_ReadsWcAndFailsForMissingFiles()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		device.Files["/var/tmp/backup.tgz"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		long size = await _platform.GetFileSizeAsync(session, "/var/tmp/backup.tgz", Ct);
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFileSizeAsync(session, "/var/tmp/absent.tgz", Ct));

		// Assert
		Assert.Equal(_archive.Length, size);
		Assert.Equal("The file was not found on the device.", exception.Message);
		Assert.DoesNotContain("absent", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the size is the number on its own line, whatever else the shell prints around it.
	/// </summary>
	[Fact]
	public async Task GetFileSizeAsync_WithANoiseLineAroundTheCount_ReadsTheCount()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { Noise = "bash: warning: setlocale: LC_ALL: cannot change locale (de_DE.UTF-8)" };
		device.Files["/var/tmp/backup.tgz"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		long size = await _platform.GetFileSizeAsync(session, "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(_archive.Length, size);
	}

	/// <summary>
	/// Verifies that free space comes from the Available column of <c>df -Pk</c>, in kibibytes.
	/// </summary>
	[Fact]
	public async Task GetFreeSpaceAsync_ReadsTheAvailableColumnInKibibytes()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { FreeKilobytes = 12_345 };
		await using DeviceSession session = await OpenAsync(device);

		// Act
		long free = await _platform.GetFreeSpaceAsync(session, "/var/tmp", "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(12_345L * 1024, free);
		Assert.Equal(["df -Pk -- '/var/tmp'"], device.Commands);
	}

	/// <summary>
	/// Verifies that a file system name with spaces (a network share) does not shift the columns: the Available column is found from the capacity.
	/// </summary>
	[Fact]
	public async Task GetFreeSpaceAsync_WithASpaceInTheFileSystemName_ReadsTheAvailableColumn()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { FreeKilobytes = 777, FileSystemName = "//nas01/my share", Noise = "warning: locale" };
		await using DeviceSession session = await OpenAsync(device);

		// Act
		long free = await _platform.GetFreeSpaceAsync(session, "/var/tmp", "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(777L * 1024, free);
	}

	/// <summary>
	/// Verifies that an absolute path with no file system measures its parent directory.
	/// </summary>
	[Fact]
	public async Task GetFreeSpaceAsync_WithNoFileSystem_MeasuresTheParentDirectory()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act
		_ = await _platform.GetFreeSpaceAsync(session, string.Empty, "/srv/data/backup.tgz", Ct);

		// Assert
		Assert.Equal(["df -Pk -- '/srv/data'"], device.Commands);
	}

	/// <summary>
	/// Verifies that the SHA-256 digest is read, and a missing file yields an error.
	/// </summary>
	[Fact]
	public async Task GetRemoteHashAsync_ReadsSha256sumOutput()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		device.Files["/var/tmp/backup.tgz"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(Convert.ToHexString(SHA256.HashData(_archive)), hash, ignoreCase: true);
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetRemoteHashAsync(session, "/var/tmp/absent.tgz", Ct));
		Assert.Equal("sha256sum < '/var/tmp/backup.tgz'", device.Commands[0]);
	}

	/// <summary>
	/// Verifies, for printed texts of fixed shapes, which one the digest reader takes: a line that starts, after blanks or a tab, with exactly sixty-four hexadecimal digits in either letter case is the digest and is returned as printed (a blank before it is dropped,
	/// the letter case is kept), and a non-hexadecimal character glued onto it is not looked at.
	/// </summary>
	/// <param name="printed">What the device prints in front of the two blanks and the dash.</param>
	/// <param name="expected">The digest that the reader returns.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
	[InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF", "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]
	[InlineData("0123456789aBcDeF0123456789aBcDeF0123456789aBcDeF0123456789aBcDeF", "0123456789aBcDeF0123456789aBcDeF0123456789aBcDeF0123456789aBcDeF")]
	[InlineData(" 0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
	[InlineData("\t0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
	[InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdefg", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
	public async Task GetRemoteHashAsync_WithAPrintedDigestOfAFixedShape_ReturnsTheDigestAsPrinted(string printed, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(printed);
		ArgumentNullException.ThrowIfNull(expected);
		const string path = "/var/tmp/backup.tgz";
		ScriptedLinuxFileDevice device = new();
		device.Files[path] = _archive;
		device.HashOverrides[path] = printed;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, path, Ct);

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies, for printed texts of fixed shapes, which ones the digest reader refuses with the fixed message: sixty-three digits, sixty-five digits (the extra digit in lower or upper case, so that the lookahead covers both cases), a text in front of the digest on
	/// its line, and a line that holds no hexadecimal run at all.
	/// </summary>
	/// <param name="printed">What the device prints in front of the two blanks and the dash.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcde")]
	[InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdefa")]
	[InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdefF")]
	[InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEFf")]
	[InlineData("x0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
	[InlineData("not a digest")]
	public async Task GetRemoteHashAsync_WithAPrintedTextThatIsNoDigest_ThrowsWithTheFixedMessage(string printed)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(printed);
		const string path = "/var/tmp/backup.tgz";
		ScriptedLinuxFileDevice device = new();
		device.Files[path] = _archive;
		device.HashOverrides[path] = printed;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetRemoteHashAsync(session, path, Ct));

		// Assert
		Assert.Equal("The device did not return a SHA-256 digest for the file.", failure.Message);
	}

	/// <summary>
	/// Verifies that a name with a backslash does not hide the digest: GNU <c>sha256sum</c> starts such a line with a backslash, so the file is read from
	/// standard input and no name is printed.
	/// </summary>
	[Fact]
	public async Task GetRemoteHashAsync_WithABackslashInTheName_ReadsTheDigest()
	{
		// Arrange
		const string path = "/var/tmp/back\\slash.bin";
		ScriptedLinuxFileDevice device = new() { Noise = "warning: locale" };
		device.Files[path] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, path, Ct);

		// Assert
		Assert.Equal(Convert.ToHexString(SHA256.HashData(_archive)), hash, ignoreCase: true);
	}

	/// <summary>
	/// Verifies that the size, space, and hash queries fail (with a fixed message that holds no device text) when the device prints no number, table, or digest,
	/// like a login shell that cannot run the command line: none of them turns silence into a value.
	/// </summary>
	[Fact]
	public async Task Queries_WhenTheDevicePrintsNoAnswer_Throw()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { QueriesFail = true };
		device.Files["/var/tmp/backup.tgz"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException size = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFileSizeAsync(session, "/var/tmp/backup.tgz", Ct));
		DeviceFileTransferException space = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFreeSpaceAsync(session, "/var/tmp", "/var/tmp/backup.tgz", Ct));
		DeviceFileTransferException hash = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetRemoteHashAsync(session, "/var/tmp/backup.tgz", Ct));

		// Assert
		Assert.Equal("The size of the file could not be read.", size.Message);
		Assert.Equal("The free space of the device file system could not be read.", space.Message);
		Assert.Equal("The device did not return a SHA-256 digest for the file.", hash.Message);
		Assert.All([size, space, hash], static exception => Assert.DoesNotContain("syntax error", exception.Message, StringComparison.Ordinal));
	}
}
