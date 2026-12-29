// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Platform.Linux;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Globalization", "CA1305:Specify IFormatProvider", Justification = "The values are integers and enumerations, which no culture changes.")]
[SuppressMessage("Globalization", "CA1310:Specify StringComparison for correctness", Justification = "The assertion keeps the comparison of the copied test.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public abstract class TarOutputMemoryStreamTest : IDisposable
{
	private const string TARGET_DIRECTORY_PATH = "/tmp";

	private readonly TarOutputMemoryStream _tarOutputMemoryStream = new(TARGET_DIRECTORY_PATH, NullLogger.Instance);

	private readonly FileInfo _testFile = new(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"), Path.GetRandomFileName()));

	private bool _disposed;

	protected TarOutputMemoryStreamTest()
	{
		_ = Directory.CreateDirectory(_testFile.Directory!.FullName);

		using FileStream fileStream = _testFile.Open(FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
		fileStream.WriteByte(13);
	}

	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	protected virtual void Dispose(bool disposing)
	{
		if (_disposed)
		{
			return;
		}

		if (disposing)
		{
			_tarOutputMemoryStream.Dispose();
			_testFile.Directory!.Delete(true);
		}

		_disposed = true;
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void TestFileExistsInTarFile()
	{
		// Given
		var actual = new List<string>();

		_tarOutputMemoryStream.Close();
		_tarOutputMemoryStream.Seek(0, SeekOrigin.Begin);

		// When
		using var tarIn = TarArchive.CreateInputTarArchive(_tarOutputMemoryStream, Encoding.Default);
		tarIn.ProgressMessageEvent += (_, entry, _) => actual.Add(entry.Name);
		tarIn.ListContents();

		// Then
		Assert.Contains(actual, file => file.EndsWith(_testFile.Name));
	}

	[UsedImplicitly]
	public sealed class FromResourceMapping : TarOutputMemoryStreamTest, IResourceMapping, IClassFixture<FromResourceMapping.HttpFixture>, IAsyncLifetime
	{
		private readonly string _testHttpUri;

		private readonly string _testFileUri;

		public FromResourceMapping(HttpFixture httpFixture)
		{
			ArgumentNullException.ThrowIfNull(httpFixture);

			_testHttpUri = httpFixture.BaseAddress;
			_testFileUri = new Uri(_testFile.FullName).ToString();
		}

		public MountType Type
			=> MountType.Bind;

		public AccessMode AccessMode
			=> AccessMode.ReadOnly;

		public string Source
			=> string.Empty;

		public string Target
			=> string.Join("/", TARGET_DIRECTORY_PATH, _testFile.Name);

		public uint UserId
			=> 0;

		public uint GroupId
			=> 0;

		public UnixFileModes FileMode
			=> Unix.FILE_MODE644;

		public async ValueTask InitializeAsync() => await _tarOutputMemoryStream.AddAsync(this)
				.ConfigureAwait(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		Task IFutureResource.CreateAsync(CancellationToken ct) => Task.CompletedTask;

		Task IFutureResource.DeleteAsync(CancellationToken ct) => Task.CompletedTask;

		public Task<byte[]> GetAllBytesAsync(CancellationToken ct = default) => File.ReadAllBytesAsync(_testFile.FullName, ct);

		[Fact]
		[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
		public async Task TestFileExistsInContainer()
		{
			// Given
			byte[] fileContent = await GetAllBytesAsync(TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			string targetFromResourceMapping = Target;

			string targetFilePath1 = string.Join("/", string.Empty, "tmp", Guid.NewGuid(), _testFile.Name);
			string targetFilePath2 = string.Join("/", string.Empty, "tmp", Guid.NewGuid(), _testFile.Name);
			string targetFilePath3 = string.Join("/", string.Empty, "tmp", Guid.NewGuid(), _testFile.Name);
			string targetFilePath4 = string.Join("/", string.Empty, "tmp", Guid.NewGuid(), _testFile.Name);
			string targetFilePath5 = string.Join("/", string.Empty, "tmp", Guid.NewGuid(), _testFile.Name);
			string targetFilePath6 = string.Join("/", string.Empty, "tmp", Guid.NewGuid(), _testFile.Name);
			string targetFilePath7 = string.Join("/", string.Empty, "tmp", Guid.NewGuid(), _testFile.Name);
			string targetFilePath8 = string.Join("/", string.Empty, "tmp", Guid.NewGuid(), _testFile.Name);
			string targetFilePath9 = string.Join("/", string.Empty, "tmp", Guid.NewGuid(), _testFile.Name);

			string targetDirectoryPath1 = string.Join("/", string.Empty, "tmp", Guid.NewGuid());
			string targetDirectoryPath2 = string.Join("/", string.Empty, "tmp", Guid.NewGuid());
			string targetDirectoryPath3 = string.Join("/", string.Empty, "tmp", Guid.NewGuid());
			string targetDirectoryPath4 = string.Join("/", string.Empty, "tmp", Guid.NewGuid());
			string targetDirectoryPath5 = string.Join("/", string.Empty, "tmp", Guid.NewGuid());
			string targetDirectoryPath6 = string.Join("/", string.Empty, "tmp", Guid.NewGuid());
			string targetDirectoryPath7 = string.Join("/", string.Empty, "tmp", Guid.NewGuid());
			string targetDirectoryPath8 = string.Join("/", string.Empty, "tmp", Guid.NewGuid());
			string targetDirectoryPath9 = string.Join("/", string.Empty, "tmp", Guid.NewGuid());
			string targetDirectoryPath10 = string.Join("/", string.Empty, "tmp", Guid.NewGuid());
			string targetDirectoryPath11 = string.Join("/", string.Empty, "tmp", Guid.NewGuid());
			string targetDirectoryPath12 = string.Join("/", string.Empty, "tmp", Guid.NewGuid());

			const string httpFileName = "test.txt";
			var httpFileUri = new Uri(new Uri(_testHttpUri), httpFileName);

			var targetFilePaths = new List<string>
			{
				targetFromResourceMapping,
				targetFilePath1,
				targetFilePath2,
				targetFilePath3,
				targetFilePath4,
				targetFilePath5,
				targetFilePath6,
				targetFilePath7,
				targetFilePath8,
				targetFilePath9,
				string.Join("/", targetDirectoryPath1, _testFile.Name),
				string.Join("/", targetDirectoryPath2, _testFile.Name),
				string.Join("/", targetDirectoryPath3, _testFile.Name),
				string.Join("/", targetDirectoryPath4, _testFile.Name),
				string.Join("/", targetDirectoryPath5, _testFile.Name),
				string.Join("/", targetDirectoryPath6, _testFile.Name),
				string.Join("/", targetDirectoryPath7, _testFile.Name),
				string.Join("/", targetDirectoryPath8, _testFile.Name),
				string.Join("/", targetDirectoryPath9, _testFile.Name),
				string.Join("/", targetDirectoryPath10, _testFile.Name),
				string.Join("/", targetDirectoryPath11, _testFile.Name),
				string.Join("/", targetDirectoryPath12, _testFile.Name)
			};

			await using IContainer container = new ContainerBuilder(CommonImages.Alpine)
				.WithEntrypoint(CommonCommands.SleepInfinity)
				.WithResourceMapping(this)
				.WithResourceMapping(_testFile, new FileInfo(targetFilePath1))
				.WithResourceMapping(new Uri(_testFileUri), new FileInfo(targetFilePath2))
				.WithResourceMapping(new Uri(_testFileUri), targetFilePath3.AsFile())
				.WithResourceMapping(httpFileUri, targetFilePath4.AsFile())
				.WithResourceMapping(fileContent, new FileInfo(targetFilePath5))
				.WithResourceMapping(fileContent, targetFilePath6.AsFile())
				.WithResourceMapping(fileContent, targetFilePath7.AsFile())
				.WithResourceMapping(_testFile.FullName.AsFile(), targetFilePath8.AsFile())
				.WithResourceMapping(_testFile.FullName.AsFile(), targetDirectoryPath1.AsDirectory())
				.WithResourceMapping(_testFile, new DirectoryInfo(targetDirectoryPath2))
				.WithResourceMapping(_testFile, new DirectoryInfo(targetDirectoryPath3))
				.WithResourceMapping(_testFile.Directory!, new DirectoryInfo(targetDirectoryPath4))
				.WithResourceMapping(_testFile.Directory!, new DirectoryInfo(targetDirectoryPath5))
				.WithResourceMapping(new Uri(_testFileUri), new DirectoryInfo(targetDirectoryPath6))
				.WithResourceMapping(new Uri(_testFileUri), targetDirectoryPath7.AsDirectory())
				.WithResourceMapping(_testFile.FullName.AsFile(), targetDirectoryPath8.AsDirectory())
				.WithResourceMapping(_testFile.Directory!.FullName.AsDirectory(), targetDirectoryPath9.AsDirectory())
				.WithResourceMapping(new Uri(_testFileUri), targetDirectoryPath12.AsDirectory())
				.Build();

			// When
			await container.StartAsync(TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			await container.CopyAsync(fileContent, targetFilePath9, ct: TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			await container.CopyAsync(_testFile.Directory.FullName, targetDirectoryPath10, ct: TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			await container.CopyAsync(_testFile.FullName, targetDirectoryPath11, ct: TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			ExecResult[] execResults = await Task.WhenAll(targetFilePaths.Select(containerFilePath => container.ExecAsync(new[] { "test", "-f", containerFilePath }, TestContext.Current.CancellationToken)))
				.ConfigureAwait(true);

			// A failure names the path, what the command wrote and what the same command answers when it runs on its own.
			var failures = new List<string>();

			for (int index = 0; index < execResults.Length; index++)
			{
				ExecResult result = execResults[index];

				if (result.ExitCode != 0)
				{
					ExecResult again = await container.ExecAsync(new[] { "test", "-f", targetFilePaths[index] }, TestContext.Current.CancellationToken)
						.ConfigureAwait(true);

					failures.Add($"[{index}] {targetFilePaths[index]}: exit code {result.ExitCode}, stdout '{result.Stdout}', stderr '{result.Stderr}'; exit code {again.ExitCode} on its own");
				}
			}

			Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
		}

		[Fact]
		[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
		public async Task TestFileHasExpectedOwnerGroupMode()
		{
			// Given
			const uint nobody = 65534;
			const uint uid = nobody;
			const uint gid = nobody;
			const UnixFileModes mode = Unix.FILE_MODE755;

			string modeOctal = Convert.ToString((int)mode, 8).PadLeft(4, '0');
			string expected = uid + ":" + gid + " " + modeOctal;

			byte[] resourceContent = Array.Empty<byte>();

			string targetFilePath1 = string.Join("/", string.Empty, "tmp", Guid.NewGuid(), _testFile.Name);
			string targetFilePath2 = string.Join("/", string.Empty, "tmp", Guid.NewGuid(), _testFile.Name);

			var targetFilePaths = new List<string>
			{
				targetFilePath1,
				targetFilePath2
			};

			await using IContainer container = new ContainerBuilder(CommonImages.Alpine)
				.WithEntrypoint(CommonCommands.SleepInfinity)
				.WithResourceMapping(resourceContent, targetFilePath1.AsFile(), uid, gid, mode)
				.Build();

			// When
			await container.StartAsync(TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			await container.CopyAsync(resourceContent, targetFilePath2, uid, gid, mode, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			ExecResult[] execResults = await Task.WhenAll(targetFilePaths.Select(containerFilePath => container.ExecAsync(new[] { "stat", "-c", "%u:%g %04a", containerFilePath }, TestContext.Current.CancellationToken)))
				.ConfigureAwait(true);

			Assert.All(execResults, result => Assert.Equal(expected, result.Stdout.Trim()));
		}

		[UsedImplicitly]
		public sealed class HttpFixture : IAsyncLifetime
		{
			private const ushort HTTP_PORT = 80;

			private readonly IContainer _container = new ContainerBuilder(CommonImages.Socat)
				.WithCommand("-v")
				.WithCommand($"TCP-LISTEN:{HTTP_PORT},crlf,reuseaddr,fork")
				.WithCommand("SYSTEM:'while read line; do [ -z \"$line\" ] && break; done; printf \"HTTP/1.1 200 OK\\nContent-Length: 0\\n\\n\"'")
				.WithPortBinding(HTTP_PORT, true)
				.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request))
				.Build();

			public string BaseAddress
				=> new UriBuilder(Uri.UriSchemeHttp, _container.Hostname, _container.GetMappedPublicPort(HTTP_PORT)).ToString();

			public ValueTask InitializeAsync() => new(_container.StartAsync());

			public ValueTask DisposeAsync() => _container.DisposeAsync();
		}
	}

	[UsedImplicitly]
	public sealed class FromFile : TarOutputMemoryStreamTest, IAsyncLifetime
	{
		public async ValueTask InitializeAsync() => await _tarOutputMemoryStream.AddAsync(_testFile, 0, 0, Unix.FILE_MODE644)
				.ConfigureAwait(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	[UsedImplicitly]
	public sealed class FromDirectory : TarOutputMemoryStreamTest, IAsyncLifetime
	{
		public async ValueTask InitializeAsync() => await _tarOutputMemoryStream.AddAsync(_testFile.Directory!, true, 0, 0, Unix.FILE_MODE644)
				.ConfigureAwait(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	public sealed class UnixFileModeTest
	{
		[Theory]
		[InlineData(Unix.FILE_MODE600, "600")]
		[InlineData(Unix.FILE_MODE644, "644")]
		[InlineData(Unix.FILE_MODE666, "666")]
		[InlineData(Unix.FILE_MODE700, "700")]
		[InlineData(Unix.FILE_MODE755, "755")]
		[InlineData(Unix.FILE_MODE777, "777")]
		[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
		public void UnixFileModeResolvesToPosixFilePermission(UnixFileModes fileMode, string posixFilePermission) => Assert.Equal(Convert.ToInt32(posixFilePermission, 8), Convert.ToInt32(fileMode));
	}
}
