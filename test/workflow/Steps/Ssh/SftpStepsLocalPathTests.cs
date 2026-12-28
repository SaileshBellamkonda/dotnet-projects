// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh.Internal;

/// <summary>
/// Proves <see cref="SftpSteps"/> rejects a disallowed <c>LocalPath</c> before ever attempting a connection.
/// </summary>
/// <remarks>
/// Neither test configures a reachable <see cref="SshOptions.Host"/>: if the rejection happened after connecting
/// (or didn't happen at all), the call would instead fail — or hang — on connection resolution, not on the
/// LocalPath check this class exists to prove runs first.
/// </remarks>
public sealed class SftpStepsLocalPathTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UploadV1Async_DisallowedLocalPath_FailsBeforeConnecting()
	{
		// AllowedLocalRoots is empty by default -- every LocalPath is disallowed.
		SshOptions options = new();
		SftpSteps steps = new(options, logger: null, meterFactory: null);
		SftpUploadRequestV1 request = new("remote/path.txt", LocalPath: "/etc/passwd");

		StepFailureException exception = await Assert
			.ThrowsAsync<StepFailureException>(() => steps.UploadV1Async(request, TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains("AllowedLocalRoots", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DownloadV1Async_NoAllowedRoots_Fails()
	{
		SshOptions options = new();
		SftpSteps steps = new(options, logger: null, meterFactory: null);
		SftpDownloadRequestV1 request = new("remote/path.txt", LocalPath: "/tmp/anywhere.txt");

		StepFailureException exception = await Assert
			.ThrowsAsync<StepFailureException>(() => steps.DownloadV1Async(request, TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains("AllowedLocalRoots", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the whole text of each refusal, which is kept in workflow history and may be matched by callers, for an
	/// upload and a download. A link is followed in both, so one that leads out of the roots is refused.
	/// </summary>
	/// <param name="upload">Whether the request is an upload.</param>
	/// <param name="fault">What is wrong with the path.</param>
	/// <param name="reason">The text after the path.</param>
	[Theory]
	[InlineData(true, "no roots", "no SshOptions.AllowedLocalRoots are configured, so every LocalPath is rejected")]
	[InlineData(false, "no roots", "no SshOptions.AllowedLocalRoots are configured, so every LocalPath is rejected")]
	[InlineData(true, "relative", "it is not an absolute path")]
	[InlineData(false, "relative", "it is not an absolute path")]
	[InlineData(true, "outside", "it does not resolve inside any configured SshOptions.AllowedLocalRoots")]
	[InlineData(false, "outside", "it does not resolve inside any configured SshOptions.AllowedLocalRoots")]
	[InlineData(true, "link out", "it does not resolve inside any configured SshOptions.AllowedLocalRoots")]
	[InlineData(false, "link out", "it does not resolve inside any configured SshOptions.AllowedLocalRoots")]
	[InlineData(true, "link loop", "it resolves through too many nested symlinks")]
	[InlineData(false, "link loop", "it resolves through too many nested symlinks")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SftpV1Async_RefusedLocalPath_SaysWhy(bool upload, string fault, string reason)
	{
		DirectoryInfo directory = Directory.CreateTempSubdirectory("sftp-steps-path-");
		try
		{
			string root = directory.CreateSubdirectory("root").FullName;
			SshOptions options = new();
			if (fault != "no roots")
			{
				options.AllowedLocalRoots.Add(root);
			}

			string localPath = fault switch
			{
				"relative" => "relative/file.txt",
				"outside" => Path.Combine(directory.FullName, "file.txt"),
				"link out" => Link(Path.Combine(root, "link"), Path.Combine(directory.FullName, "target")),
				"link loop" => Link(Path.Combine(root, "loop"), Path.Combine(root, "loop")),
				_ => Path.Combine(root, "file.txt"),
			};
			SftpSteps steps = new(options, logger: null, meterFactory: null);
			CancellationToken cancellationToken = TestContext.Current.CancellationToken;

			StepFailureException exception = await Assert
				.ThrowsAsync<StepFailureException>(() => upload
					? steps.UploadV1Async(new SftpUploadRequestV1("remote/path.txt", LocalPath: localPath), cancellationToken)
					: steps.DownloadV1Async(new SftpDownloadRequestV1("remote/path.txt", LocalPath: localPath), cancellationToken))
				.ConfigureAwait(true);

			Assert.Equal($"LocalPath '{localPath}' is not allowed: {reason}.", exception.Message);
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	/// <summary>
	/// A download writes a temporary file beside its target, which for an allowed root, there or missing, is outside every root.
	/// </summary>
	/// <param name="path">What the local path names.</param>
	[Theory]
	[InlineData("the root")]
	[InlineData("a missing root")]
	[InlineData("a folder")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DownloadV1Async_ToARootOrAFolder_FailsBeforeConnecting(string path)
	{
		DirectoryInfo directory = Directory.CreateTempSubdirectory("sftp-steps-path-");
		try
		{
			string root = Path.Combine(directory.FullName, "root");
			if (path != "a missing root")
			{
				Directory.CreateDirectory(root);
			}

			string localPath = path == "a folder" ? Directory.CreateDirectory(Path.Combine(root, "folder")).FullName : root;
			SshOptions options = new();
			options.AllowedLocalRoots.Add(root);
			SftpSteps steps = new(options, logger: null, meterFactory: null);

			StepFailureException exception = await Assert
				.ThrowsAsync<StepFailureException>(
					() => steps.DownloadV1Async(new SftpDownloadRequestV1("remote/path.txt", LocalPath: localPath), TestContext.Current.CancellationToken))
				.ConfigureAwait(true);

			Assert.Equal($"LocalPath '{localPath}' is not allowed: it is a folder or a configured root, where no file is written.", exception.Message);
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	/// <summary>A download that replaces a file keeps its permission bits, so a private file does not become readable by others.</summary>
	/// <param name="mode">The permissions of the replaced file.</param>
	[Theory]
	[InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite)]
	[InlineData(UnixFileMode.UserRead)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WriteDownloadAsync_OverAFile_KeepsItsPermissions(UnixFileMode mode)
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Unix permissions only.");
			return;
		}

		DirectoryInfo directory = Directory.CreateTempSubdirectory("sftp-steps-path-");
		try
		{
			string target = Path.Combine(directory.FullName, "secret.txt");
			CancellationToken cancellationToken = TestContext.Current.CancellationToken;
			await File.WriteAllTextAsync(target, "old", cancellationToken).ConfigureAwait(true);
			File.SetUnixFileMode(target, mode);
			string destination = SftpSteps.ResolveLocalPath(target, [directory.FullName], ConfinedPathIntent.Write);

			long byteCount = await SftpSteps.WriteDownloadAsync(destination, [directory.FullName], overwrite: true, Content, cancellationToken)
				.ConfigureAwait(true);

			Assert.Equal(3, byteCount);
			Assert.Equal("new", await File.ReadAllTextAsync(target, cancellationToken).ConfigureAwait(true));
			Assert.Equal(mode, File.GetUnixFileMode(target));
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	/// <summary>
	/// The path is checked before the connection is opened, which takes time. A folder of it that became a link since then gets no content.
	/// </summary>
	/// <param name="inside">Whether the link leads to another folder below the root.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WriteDownloadAsync_WhenAFolderBecameALink_WritesNothing(bool inside)
	{
		DirectoryInfo directory = Directory.CreateTempSubdirectory("sftp-steps-path-");
		try
		{
			string root = directory.CreateSubdirectory("root").FullName;
			string folder = Directory.CreateDirectory(Path.Combine(root, "folder")).FullName;
			DirectoryInfo other = Directory.CreateDirectory(Path.Combine(inside ? root : directory.FullName, "other"));
			string destination = SftpSteps.ResolveLocalPath(Path.Combine(folder, "file.txt"), [root], ConfinedPathIntent.Write);
			Directory.Delete(folder);
			_ = Link(folder, other.FullName);
			bool downloaded = false;

			_ = await Assert.ThrowsAsync<StepFailureException>(() => SftpSteps.WriteDownloadAsync(
				destination,
				[root],
				overwrite: true,
				(target, token) =>
				{
					downloaded = true;
					return Content(target, token);
				},
				TestContext.Current.CancellationToken)).ConfigureAwait(true);

			Assert.False(downloaded);
			Assert.Empty(other.GetFileSystemInfos());
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	private static Task Content(Stream target, CancellationToken cancellationToken) => target.WriteAsync("new"u8.ToArray(), cancellationToken).AsTask();

	private static string Link(string link, string target)
	{
		try
		{
			File.CreateSymbolicLink(link, target);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
		}

		return link;
	}
}
