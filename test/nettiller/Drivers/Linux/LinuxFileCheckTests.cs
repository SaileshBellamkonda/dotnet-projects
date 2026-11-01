// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of how <see cref="LinuxFileTransferCommandSet"/> reads the reply of <c>df -Pk</c> for the free space of a directory, and that it asks the device nothing to find the default directory.
/// </summary>
/// <remarks>The shapes of the table follow the POSIX description of <c>df</c> (the header, the columns in kibibyte blocks, the capacity with a percent sign) and the GNU variant of the header.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxFileCheckTests
{
	private const string COMMAND = "df -Pk -- '/var/tmp'";

	private const string FILE = "/var/tmp/backup.tgz";

	private readonly ManualTimeProvider _time = new();

	private readonly LinuxFileTransferCommandSet _platform = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies the fixed facts of the platform: its name, the digest algorithm, the three hundred seconds the digest may take, the default directory, and staged uploads.
	/// </summary>
	[Fact]
	public void Platform_DeclaresTheDigestWaitAndTheDefaultDirectory()
	{
		// Arrange and Act
		LinuxFileTransferCommandSet platform = new();

		// Assert
		Assert.Equal("linux", platform.Name);
		Assert.Equal(FileHashAlgorithm.Sha256, platform.HashAlgorithm);
		Assert.Equal(TimeSpan.FromSeconds(300), platform.HashTimeout);
		Assert.Equal("/var/tmp", platform.DefaultFileSystem);
		Assert.True(platform.StagesUploads);
	}

	/// <summary>
	/// Verifies that the default directory is returned without a single write to the device.
	/// </summary>
	[Fact]
	public async Task DetectFileSystemAsync_ReturnsTheDefaultWithoutWriting()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		string fileSystem = await _platform.DetectFileSystemAsync(session, Ct);

		// Assert
		Assert.Equal("/var/tmp", fileSystem);
		Assert.Equal(writesBefore, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that the free space is the Available column of the first data line, in kibibytes converted to bytes: the header may be the GNU one, a line of noise may stand before it, the name of the file system may hold
	/// spaces, the figure may be zero, the capacity may be 0%, 1% or a dash, and the first of two data lines counts.
	/// </summary>
	/// <param name="table">What the device prints for the command.</param>
	/// <param name="kibibytes">The Available figure.</param>
	[Theory]
	[InlineData("Filesystem     1K-blocks    Used Available Use% Mounted on\r\n/dev/sda1        1000000  500000     12345  98% /var\r\n", 12345L)]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  500000     12345  50% /var\r\n", 12345L)]
	[InlineData("warning: locale not set\r\nFilesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  500000     12345  50% /var\r\n", 12345L)]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n//nas01/my share        1000000  500000     777  50% /mnt/share\r\n", 777L)]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  1000000     0  100% /var\r\n", 0L)]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  500000     111  50% /var\r\n/dev/sdb1        1000000  500000     222  50% /srv\r\n", 111L)]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\nnone        1000000  500000     333  - /var\r\n", 333L)]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  500000     444  0% /var\r\n", 444L)]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  500000     555  1% /var\r\n", 555L)]
	public async Task GetFreeSpaceAsync_ParsesTheAvailableColumn(string table, long kibibytes)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(COMMAND + "\n", Reply(table, transport));

		// Act
		long free = await _platform.GetFreeSpaceAsync(session, "/var/tmp", FILE, Ct);

		// Assert
		Assert.Equal(kibibytes * 1024, free);
	}

	/// <summary>
	/// Verifies that a reply the reader cannot use is an error with a fixed message and not a figure: no header, a header without the Available column, a header in lower case or in another language, a header alone,
	/// a name wrapped onto a line of its own, a capacity without a percent sign, a capacity that is only a percent sign or holds a character that is no digit, a Used or total column that is no number (either one, or both), a negative Available figure, and an error text.
	/// </summary>
	/// <param name="table">What the device prints for the command.</param>
	[Theory]
	[InlineData("/dev/sda1        1000000  500000     12345  50% /var\r\n")]
	[InlineData("Filesystem     1024-blocks    Used Free Capacity Mounted on\r\n/dev/sda1        1000000  500000     12345  50% /var\r\n")]
	[InlineData("filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  500000     12345  50% /var\r\n")]
	[InlineData("Dateisystem     1K-Bloecke    Benutzt Verfuegbar Verw% Eingehaengt auf\r\n/dev/sda1        1000000  500000     12345  50% /var\r\n")]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n")]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/mapper/volume-with-a-long-name\r\n        1000000  500000     12345  50% /var\r\n")]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  500000     12345  50 /var\r\n")]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        total  used     12345  50% /var\r\n")]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        total  500000     12345  50% /var\r\n")]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  used     12345  50% /var\r\n")]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\nnone        total  used     333  - /var\r\n")]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  500000     12345  % /var\r\n")]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  500000     12345  ab% /var\r\n")]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  500000     12345  5x% /var\r\n")]
	[InlineData("Filesystem     1024-blocks    Used Available Capacity Mounted on\r\n/dev/sda1        1000000  500000     -5  50% /var\r\n")]
	[InlineData("df: /var/tmp: No such file or directory\r\n")]
	public async Task GetFreeSpaceAsync_WithAReplyThatIsNoTable_ThrowsWithoutDeviceText(string table)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(COMMAND + "\n", Reply(table, transport));

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFreeSpaceAsync(session, "/var/tmp", FILE, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.DoesNotContain("/var", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("df:", failure.Message, StringComparison.Ordinal);
	}

	private static string Reply(string body, ScriptedDeviceTransport transport) => COMMAND + "\r\n" + body + transport.Prompt;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenAsync()
	{
		ScriptedLinuxFileDevice device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		return (session, transport);
	}
}
