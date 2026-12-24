// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Management.Compliance;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonFileComplianceScanSinkTests : IDisposable
{
	private readonly string _directory = Directory.CreateTempSubdirectory("nettiller-sink-").FullName;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => Directory.Delete(_directory, recursive: true);

	[Fact]
	public async Task PublishAsync_WithTheSameKeyAgain_ReplacesTheOneFile()
	{
		JsonFileComplianceScanSink sink = new(_directory);

		await sink.PublishAsync(Report("cmdb-1"), null, "run-1.cmdb-1", Ct);
		await sink.PublishAsync(Report("cmdb-2"), null, "run-1.cmdb-1", Ct);

		string file = Assert.Single(Directory.GetFiles(_directory));
		Assert.Equal("run-1.cmdb-1.json", Path.GetFileName(file));
		using JsonDocument json = JsonDocument.Parse(await File.ReadAllBytesAsync(file, Ct));
		Assert.Equal("cmdb-2", json.RootElement.GetProperty("report").GetProperty("deviceKey").GetString());
		Assert.Equal("run-1.cmdb-1", json.RootElement.GetProperty("idempotencyKey").GetString());
		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
		}
	}

	[Fact]
	public async Task PublishAsync_OfADriftAlone_WritesIt()
	{
		JsonFileComplianceScanSink sink = new(Path.Combine(_directory, "new"));
		ConfigDrift drift = new()
		{
			DeviceKey = "cmdb-1",
			Source = ConfigSource.Running,
			DeviceType = "cisco_ios",
			Status = ConfigDriftStatus.Changed,
		};

		await sink.PublishAsync(null, drift, "run-2", Ct);

		using JsonDocument json = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(_directory, "new", "run-2.json"), Ct));
		Assert.Equal("Changed", json.RootElement.GetProperty("drift").GetProperty("status").GetString());
		Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("report").ValueKind);
	}

	[Theory]
	[InlineData("")]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("../escape")]
	[InlineData("a/b")]
	[InlineData("a\\b")]
	[InlineData("a:b")]
	[InlineData(".hidden")]
	[InlineData("nul")]
	[InlineData("COM1.x")]
	[InlineData("a b")]
	[InlineData("a\n")]
	public async Task PublishAsync_WithAKeyThatIsNoFileName_WritesNothing(string key)
	{
		JsonFileComplianceScanSink sink = new(_directory);

		_ = await Assert.ThrowsAsync<ArgumentException>(() => sink.PublishAsync(Report("cmdb-1"), null, key, Ct));

		Assert.Empty(Directory.GetFileSystemEntries(_directory));
	}

	[Fact]
	public async Task PublishAsync_WithATooLongKeyOrNothing_Throws()
	{
		JsonFileComplianceScanSink sink = new(_directory);

		_ = await Assert.ThrowsAsync<ArgumentException>(() => sink.PublishAsync(Report("cmdb-1"), null, new string('a', JsonFileComplianceScanSink.MAX_KEY_LENGTH + 1), Ct));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => sink.PublishAsync(null, null, "run-1", Ct));
		await sink.PublishAsync(Report("cmdb-1"), null, new string('a', JsonFileComplianceScanSink.MAX_KEY_LENGTH), Ct);
	}

	// A file stands where the directory should be. The path is not in the message.
	[Fact]
	public async Task PublishAsync_WhenTheFileCannotBeWritten_ThrowsFixedText()
	{
		string blocked = Path.Combine(_directory, "blocked");
		await File.WriteAllTextAsync(blocked, string.Empty, Ct);
		JsonFileComplianceScanSink sink = new(blocked);

		IOException failure = await Assert.ThrowsAsync<IOException>(() => sink.PublishAsync(Report("cmdb-1"), null, "run-1", Ct));

		Assert.Equal("The compliance report could not be written.", failure.Message);
		Assert.Null(failure.InnerException);
	}

	[Fact]
	public void LogBlock_IsFree() => LogEventBlocks.Check(ComplianceLogBlock.OWNER, ComplianceLogBlock.Block);

	private static ComplianceDeviceReport Report(string key) => new() { DeviceKey = key, Results = [] };
}
