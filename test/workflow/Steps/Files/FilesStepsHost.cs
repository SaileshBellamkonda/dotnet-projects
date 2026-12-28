// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The Files steps as a host registers them, with one allowed and one read-only folder below a temporary folder.</summary>
internal sealed class FilesStepsHost : IDisposable
{
	private readonly DirectoryInfo _temporary = Directory.CreateTempSubdirectory("files-steps-");
	private readonly ServiceProvider _provider;

	public FilesStepsHost(Action<FileStepOptions>? configure = null)
	{
		Root = Directory.CreateDirectory(Path.Join(_temporary.FullName, "allowed")).FullName;
		ReadOnly = Directory.CreateDirectory(Path.Join(_temporary.FullName, "readonly")).FullName;
		Outside = Directory.CreateDirectory(Path.Join(_temporary.FullName, "outside")).FullName;

		ServiceCollection services = [];
		services.Configure<FileStepOptions>(Microsoft.Extensions.Options.Options.DefaultName, options =>
		{
			options.AllowedRoots.Add(Root);
			options.ReadOnlyRoots.Add(ReadOnly);
			configure?.Invoke(options);
		});
		new RecordingStepWorkerBuilder(services).AddFilesSteps();
		_provider = services.BuildServiceProvider();

		// A test may name a folder while it configures, so the options are made here and not at the first step
		_ = _provider.GetRequiredService<IOptionsMonitor<FileStepOptions>>().Get(Microsoft.Extensions.Options.Options.DefaultName);
		Steps = _provider.GetRequiredService<IFilesSteps>();
	}

	public IFilesSteps Steps { get; }

	/// <summary>Gets the allowed root.</summary>
	public string Root { get; }

	/// <summary>Gets the read-only root.</summary>
	public string ReadOnly { get; }

	/// <summary>Gets a folder that is in no root.</summary>
	public string Outside { get; }

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public static string Put(string folder, string name, string text = "content")
	{
		string path = Path.Join(folder, name);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, text);
		return path;
	}

	public static Task<string> TextAsync(string path) => File.ReadAllTextAsync(path, Token);

	public static Task<byte[]> BytesAsync(string path) => File.ReadAllBytesAsync(path, Token);

	public static string LinkFile(string link, string target) => Link(() => File.CreateSymbolicLink(link, target));

	public static string LinkFolder(string link, string target) => Link(() => Directory.CreateSymbolicLink(link, target));

	/// <summary>Lists every file and folder of the test, so that a refused step can be shown to have left nothing behind.</summary>
	public string[] Snapshot()
		=> [.. Directory.EnumerateFileSystemEntries(_temporary.FullName, "*", SearchOption.AllDirectories)
			.Select(path => Path.GetRelativePath(_temporary.FullName, path))
			.Order(StringComparer.Ordinal)];

	public Task<FileReadResultV1> ReadAsync(string path, bool asBase64 = false)
		=> Steps.ReadV1Async(new FileReadRequestV1(path, asBase64), Token);

	public Task<FileWriteResultV1> WriteAsync(string path, string? text = null, string? base64 = null, bool overwrite = false)
		=> Steps.WriteV1Async(new FileWriteRequestV1(path, text, base64, overwrite), Token);

	public Task<FileTransferResultV1> CopyAsync(string source, string destination, bool overwrite = false)
		=> Steps.CopyV1Async(new FileTransferRequestV1(source, destination, overwrite), Token);

	public Task<FileTransferResultV1> MoveAsync(string source, string destination, bool overwrite = false)
		=> Steps.MoveV1Async(new FileTransferRequestV1(source, destination, overwrite), Token);

	public Task<FileDeleteResultV1> DeleteAsync(string path, bool recursive = false, bool ignoreMissing = true)
		=> Steps.DeleteV1Async(new FileDeleteRequestV1(path, recursive, ignoreMissing), Token);

	public Task<FileListResultV1> ListAsync(string path, string? pattern = null, bool recursive = false, int? maxEntries = null)
		=> Steps.ListV1Async(new FileListRequestV1(path, pattern, recursive, maxEntries), Token);

	public Task<FileHashResultV1> HashAsync(string path, FileHashAlgorithm algorithm = FileHashAlgorithm.Sha256)
		=> Steps.HashV1Async(new FileHashRequestV1(path, algorithm), Token);

	public Task<FileArchiveResultV1> ArchiveAsync(FileArchiveFormat format, string destination, bool overwrite, params string[] sources)
		=> Steps.ArchiveV1Async(new FileArchiveRequestV1(sources, destination, format, overwrite), Token);

	public Task<FileExtractResultV1> ExtractAsync(string source, string destination, FileArchiveFormat? format = null, bool overwrite = false)
		=> Steps.ExtractV1Async(new FileExtractRequestV1(source, destination, format, overwrite), Token);

	public void Dispose()
	{
		_provider.Dispose();
		_temporary.Delete(recursive: true);
	}

	private static string Link(Func<FileSystemInfo> create)
	{
		try
		{
			return create().FullName;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
			return string.Empty;
		}
	}
}
