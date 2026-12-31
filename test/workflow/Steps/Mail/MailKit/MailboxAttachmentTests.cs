// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Where an attachment may be written and what is written there, against a scripted server.</summary>
/// <remarks>The rules for the target are those of the file and download steps: see <c>ConfinedPathResolver</c> and <c>AtomicFileWriter</c>.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MailboxAttachmentTests
{
	// Two attachments: three bytes under a name that is a path, and a message
	private const string MESSAGE = "Subject: files\r\nContent-Type: multipart/mixed; boundary=part\r\n\r\n"
		+ "--part\r\nContent-Type: text/plain\r\n\r\nsee the files\r\n"
		+ "--part\r\nContent-Type: application/pdf\r\nContent-Disposition: attachment; filename=\"../../evil.sh\"\r\n"
		+ "Content-Transfer-Encoding: base64\r\n\r\nAQID\r\n"
		+ "--part\r\nContent-Type: message/rfc822\r\nContent-Disposition: attachment\r\n\r\nSubject: inner\r\n\r\ninner text\r\n"
		+ "--part--\r\n";

	private static readonly byte[] _content = [1, 2, 3];

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Saving_WritesTheContentToTheGivenPath_AndTheNameOfTheSenderGoesNowhere()
	{
		using AttachmentFolder folder = new();
		string target = Path.Combine(folder.Allowed, "report.pdf");

		MailboxSaveAttachmentResultV1 result = await SaveAsync(folder.Allowed, target).ConfigureAwait(true);

		Assert.Equal(target, result.LocalPath);
		Assert.Equal(_content, await File.ReadAllBytesAsync(target, Token).ConfigureAwait(true));
		Assert.Equal(3, result.ByteCount);
		Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(_content)), result.Sha256);
		Assert.Equal("../../evil.sh", result.Name);
		Assert.Equal("application/pdf", result.MediaType);
		Assert.Equal(target, Assert.Single(Directory.GetFileSystemEntries(Directory.GetParent(folder.Allowed)!.FullName, "*", SearchOption.AllDirectories),
			static entry => File.Exists(entry)));
	}

	[Fact]
	public async Task Saving_AnAttachedMessage_WritesTheMessage()
	{
		using AttachmentFolder folder = new();
		string target = Path.Combine(folder.Allowed, "inner.eml");

		MailboxSaveAttachmentResultV1 result = await SaveAsync(folder.Allowed, target, attachment: 1).ConfigureAwait(true);

		Assert.Equal("message/rfc822", result.MediaType);
		Assert.Contains("Subject: inner", await File.ReadAllTextAsync(target, Token).ConfigureAwait(true), StringComparison.Ordinal);
	}

	// The path is refused before the server is contacted. "{root}" stands for the allowed root, "{outside}" for the folder above it
	[Theory]
	[InlineData("{outside}/file.bin")]
	[InlineData("{root}/../file.bin")]
	[InlineData("file.bin")]
	[InlineData("{root}")]
	[InlineData("{root}/")]
	[InlineData("{root}/sub")]
	[InlineData("{root}/sub/")]
	[InlineData("{root}/missing/file.bin")]
	[InlineData("{root}/a\0b")]
	[InlineData(" ")]
	public async Task Saving_ToAPathThatIsNotAllowed_MakesNoConnection(string pattern)
	{
		ArgumentNullException.ThrowIfNull(pattern);
		using AttachmentFolder folder = new();
		_ = Directory.CreateDirectory(Path.Combine(folder.Allowed, "sub"));
		string target = pattern
			.Replace("{root}", folder.Allowed, StringComparison.Ordinal)
			.Replace("{outside}", Directory.GetParent(folder.Allowed)!.FullName, StringComparison.Ordinal);
		FakeImapServer server = Server();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => SaveAsync(server, folder.Allowed, target)).ConfigureAwait(true);

		Assert.Equal(0, server.Connections);
		Assert.Empty(Directory.GetFiles(Directory.GetParent(folder.Allowed)!.FullName, "*", SearchOption.AllDirectories));
	}

	[Fact]
	public async Task Saving_WithoutAllowedRoots_MakesNoConnection()
	{
		using AttachmentFolder folder = new();
		FakeImapServer server = Server();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => SaveAsync(server, root: null, Path.Combine(folder.Allowed, "file.bin"))).ConfigureAwait(true);

		Assert.Equal(0, server.Connections);
	}

	[Fact]
	public void Starting_WithARelativeRoot_IsRefused()
	{
		using ServiceProvider provider = MailboxHost
			.Services(MailboxHost.Connection("box", 1), static options => options.AllowedRoots.Add("relative"))
			.BuildServiceProvider();

		Assert.Throws<Microsoft.Extensions.Options.OptionsValidationException>(() => provider.Steps());
	}

	[Fact]
	public async Task Saving_ThroughALinkThatLeadsOutside_IsRefused()
	{
		using AttachmentFolder folder = new();
		string outside = folder.Outside("kept.bin", [9]);
		string link = Path.Combine(folder.Allowed, "link.bin");
		try
		{
			_ = File.CreateSymbolicLink(link, outside);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
		}

		_ = await Assert.ThrowsAsync<StepFailureException>(() => SaveAsync(folder.Allowed, link, overwrite: true)).ConfigureAwait(true);

		Assert.Equal([9], await File.ReadAllBytesAsync(outside, Token).ConfigureAwait(true));
	}

	// The folder passed the first check and is a link to another place by the time the content is there
	[Fact]
	public async Task Saving_IntoAFolderThatBecameALinkWhileTheStepRan_WritesNothingThere()
	{
		using AttachmentFolder folder = new();
		string sub = Directory.CreateDirectory(Path.Combine(folder.Allowed, "sub")).FullName;
		string elsewhere = Directory.CreateDirectory(Path.Combine(Directory.GetParent(folder.Allowed)!.FullName, "elsewhere")).FullName;

		// Probed here: a skip inside the handler of the server would not reach the test
		string probe = Path.Combine(folder.Allowed, "probe");
		try
		{
			_ = Directory.CreateSymbolicLink(probe, elsewhere);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
		}

		Directory.Delete(probe);
		FakeImapServer server = new()
		{
			Handle = async command =>
			{
				if (command.Name != "FETCH")
				{
					return false;
				}

				Directory.Delete(sub);
				_ = Directory.CreateSymbolicLink(sub, elsewhere);
				return await MailboxStepsTests.AnswerFetchAsync(command, MESSAGE).ConfigureAwait(false);
			},
		};
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => SaveAsync(server, folder.Allowed, Path.Combine(sub, "file.bin"))).ConfigureAwait(true);

		Assert.Empty(Directory.GetFileSystemEntries(elsewhere));
	}

	// A step that runs again finds what it wrote
	[Fact]
	public async Task Saving_WhereTheSameContentIs_Succeeds_AndOtherContentIsKept()
	{
		using AttachmentFolder folder = new();
		string same = folder.Inside("same.bin", _content);
		string other = folder.Inside("other.bin", [3, 2, 1]);
		DateTime written = File.GetLastWriteTimeUtc(same);

		MailboxSaveAttachmentResultV1 again = await SaveAsync(folder.Allowed, same).ConfigureAwait(true);
		StepFailureException refused = await Assert.ThrowsAsync<StepFailureException>(() => SaveAsync(folder.Allowed, other)).ConfigureAwait(true);

		Assert.Equal(3, again.ByteCount);
		Assert.Equal(written, File.GetLastWriteTimeUtc(same));
		Assert.Contains("may not be replaced", refused.Message, StringComparison.Ordinal);
		Assert.Equal([3, 2, 1], await File.ReadAllBytesAsync(other, Token).ConfigureAwait(true));
	}

	[Fact]
	public async Task Saving_WithOverwrite_ReplacesTheFile_AndKeepsItsPermissions()
	{
		using AttachmentFolder folder = new();
		string target = folder.Inside("old.bin", [3, 2, 1]);
		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(target, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}

		_ = await SaveAsync(folder.Allowed, target, overwrite: true).ConfigureAwait(true);

		Assert.Equal(_content, await File.ReadAllBytesAsync(target, Token).ConfigureAwait(true));
		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(target));
		}

		Assert.Equal(target, Assert.Single(Directory.GetFiles(folder.Allowed)));
	}

	// An attachment that is cut would be saved as if it were whole, so nothing is written
	[Fact]
	public async Task Saving_FromAMessageLargerThanTheLimit_WritesNothing()
	{
		using AttachmentFolder folder = new();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => SaveAsync(folder.Allowed, Path.Combine(folder.Allowed, "file.bin"), maxMessageBytes: MESSAGE.Length - 1)).ConfigureAwait(true);

		Assert.Contains("MaxMessageBytes", exception.Message, StringComparison.Ordinal);
		Assert.Empty(Directory.GetFileSystemEntries(folder.Allowed));
	}

	[Theory]
	[InlineData(2)]
	[InlineData(-1)]
	public async Task Saving_AnAttachmentThatIsNotThere_WritesNothing(int attachment)
	{
		using AttachmentFolder folder = new();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => SaveAsync(folder.Allowed, Path.Combine(folder.Allowed, "file.bin"), attachment)).ConfigureAwait(true);

		Assert.Contains("attachment", exception.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Empty(Directory.GetFileSystemEntries(folder.Allowed));
	}

	private static FakeImapServer Server() => new() { Handle = static command => MailboxStepsTests.AnswerFetchAsync(command, MESSAGE) };

	private static async Task<MailboxSaveAttachmentResultV1> SaveAsync(
		string root, string target, int attachment = 0, bool overwrite = false, int? maxMessageBytes = null)
	{
		FakeImapServer server = Server();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(false);
		return await SaveAsync(server, root, target, attachment, overwrite, maxMessageBytes).ConfigureAwait(false);
	}

	private static async Task<MailboxSaveAttachmentResultV1> SaveAsync(
		FakeImapServer server, string? root, string target, int attachment = 0, bool overwrite = false, int? maxMessageBytes = null)
	{
		ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", server.Port), options =>
		{
			if (root is not null)
			{
				options.AllowedRoots.Add(root);
			}

			options.MaxMessageBytes = maxMessageBytes ?? options.MaxMessageBytes;
		}).BuildServiceProvider();
		await using ConfiguredAsyncDisposable scope = provider.ConfigureAwait(false);
		return await provider.Steps()
			.SaveAttachmentV1Async(new MailboxSaveAttachmentRequestV1("box", 3, 7, attachment, target, Overwrite: overwrite), cancellationToken: Token)
			.ConfigureAwait(false);
	}
}
