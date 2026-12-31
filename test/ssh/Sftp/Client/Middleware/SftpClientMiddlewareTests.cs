// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Text;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Sftp.Client.Middleware;
using GoldBull.Ssh.Sftp.FileSystem;
using GoldBull.Ssh.Sftp.Models;

namespace GoldBull.Ssh.Sftp.Client.Tests.Middleware;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpClientMiddlewareTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly SftpGate _gate = new();

	public SftpClientMiddlewareTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(60));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWSFTP-010")]
	public async Task EachSingleOperation_AsksOnce_BeforeItsFirstPacket()
	{
		await using MiddlewareHost host = await StartAsync();
		const string file = "/file";
		const string folder = "/folder";
		await File.WriteAllTextAsync(host.Remote("file"), "content", Token);
		List<int> heard = [];
		_gate.Sees = _ => heard.Add(host.Asked.Count);
		List<(int Calls, int Heard)> before = [];

		async Task OnceAsync(SshSftpClientOperation operation, string? path, string? target, Func<Task> run)
		{
			_gate.Clear();
			heard.Clear();
			int asked = host.Asked.Count;
			await run();
			SshSftpClientMiddlewareContext context = Assert.Single(_gate.Calls);
			Assert.Equal(operation, context.Operation);
			Assert.Equal(path, context.Path);
			Assert.Equal(target, context.TargetPath);
			Assert.Equal(asked, Assert.Single(heard));
		}

		await OnceAsync(SshSftpClientOperation.ResolvePath, file, null, async () => _ = await host.Sftp.GetRealPathAsync(file, Token));
		await OnceAsync(SshSftpClientOperation.ReadAttributes, file, null, async () => _ = await host.Sftp.GetAttributesAsync(file, followFinalLink: true, Token));
		await OnceAsync(SshSftpClientOperation.SetAttributes, file, null, async () => await host.Sftp.SetAttributesAsync(file, new SshSftpAttributes { Permissions = 0x1A4 }, Token));
		await OnceAsync(SshSftpClientOperation.OpenForReading, file, null, async () => await (await host.Sftp.OpenFileAsync(file, Reading(), Token)).DisposeAsync());
		await OnceAsync(SshSftpClientOperation.OpenForWriting, file, null, async () => await (await host.Sftp.OpenFileAsync(file, Writing(), Token)).DisposeAsync());
		await OnceAsync(SshSftpClientOperation.CreateDirectory, folder, null, async () => await host.Sftp.CreateDirectoryAsync(folder, new SshSftpAttributes(), Token));
		await OnceAsync(SshSftpClientOperation.ReadDirectory, folder, null, async () =>
		{
			await foreach (SshSftpEntry _ in host.Sftp.ReadDirectoryAsync(folder, Token))
			{
			}
		});
		await OnceAsync(SshSftpClientOperation.RemoveDirectory, folder, null, async () => await host.Sftp.RemoveDirectoryAsync(folder, Token));
		await OnceAsync(SshSftpClientOperation.CreateSymbolicLink, "/link", file, async () => await host.Sftp.CreateSymbolicLinkAsync("/link", file, Token));
		await OnceAsync(SshSftpClientOperation.ReadLink, "/link", null, async () => _ = await host.Sftp.ReadLinkAsync("/link", Token));
		await OnceAsync(SshSftpClientOperation.CreateHardLink, "/hard", file, async () => await host.Sftp.CreateHardLinkAsync("/hard", file, Token));
		await OnceAsync(SshSftpClientOperation.Rename, file, "/moved", async () => await host.Sftp.RenameAsync(file, "/moved", cancellationToken: Token));
		await OnceAsync(SshSftpClientOperation.Remove, "/moved", null, async () => await host.Sftp.RemoveFileAsync("/moved", Token));
	}

	[Fact]
	[Trait("Case", "TC-MWSFTP-010")]
	public async Task EachExtensionOperation_AsksOnce()
	{
		await using MiddlewareHost host = await StartAsync();
		_gate.Refuses = static _ => true;
		const string file = "/file";

		await RefusedAsync(async () => _ = await host.Sftp.GetHomeDirectoryAsync("tester", Token));
		await RefusedAsync(async () => _ = await host.Sftp.CreateTemporaryDirectoryAsync(Token));
		await RefusedAsync(async () => _ = await host.Sftp.GetSpaceAsync(file, Token));
		await RefusedAsync(async () => await host.Sftp.CopyFileAsync(file, "/copy", cancellationToken: Token));
		await RefusedAsync(async () => _ = await host.Sftp.SendExtensionRequestAsync("own@tests.invalid", ReadOnlyMemory<byte>.Empty, Token));

		Assert.Equal(
			[
				SshSftpClientOperation.ReadHomeDirectory,
				SshSftpClientOperation.CreateTemporaryDirectory,
				SshSftpClientOperation.ReadSpace,
				SshSftpClientOperation.CopyFile,
				SshSftpClientOperation.Extension,
			],
			_gate.Calls.Select(static call => call.Operation));
		Assert.Equal("own@tests.invalid", _gate.Calls[^1].ExtensionName);
		Assert.Empty(host.Asked);
	}

	[Fact]
	[Trait("Case", "TC-MWSFTP-011")]
	public async Task ARefusedOperation_SendsNothing_AndIsRecorded()
	{
		await using MiddlewareHost host = await StartAsync();
		const string file = "/file";
		await File.WriteAllTextAsync(host.Remote("file"), "content", Token);
		_gate.Refuses = static _ => true;

		await RefusedAsync(async () => await host.Sftp.RemoveFileAsync(file, Token));
		await RefusedAsync(async () => await host.Sftp.RenameAsync(file, "/moved", cancellationToken: Token));
		await RefusedAsync(async () => _ = await host.Sftp.OpenFileAsync(file, Writing(), Token));

		Assert.Empty(host.Asked);
		Assert.Equal("content", await File.ReadAllTextAsync(host.Remote("file"), Token));
		Assert.Single(Directory.GetFileSystemEntries(host.Root));
		SshAuditEvent[] denied = [.. host.Events.Where(static item => item.Type == SshAuditEventTypes.FILE_OPERATION)];
		Assert.Equal(["Remove", "Rename", "OpenForWriting"], denied.Select(static item => item.Action));
		Assert.All(denied, item =>
		{
			Assert.Equal(SshAuditOutcome.Denied, item.Outcome);
			Assert.Equal(file, item.Target);
			Assert.Equal("tests/sftp", item.Properties!["middleware"]);
		});
	}

	[Fact]
	[Trait("Case", "TC-MWSFTP-012")]
	public async Task ArgumentChecks_ComeBeforeTheMiddleware()
	{
		await using MiddlewareHost host = await StartAsync();

		await Assert.ThrowsAsync<ArgumentNullException>(async () => await host.Sftp.RemoveFileAsync(null!, Token));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await host.Sftp.RenameAsync("a", null!, cancellationToken: Token));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => _ = await host.Sftp.OpenFileAsync(null!, Writing(), Token));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await host.Sftp.CreateDirectoryAsync(null!, new SshSftpAttributes(), Token));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => _ = await host.Sftp.DownloadAsync(null!, Stream.Null, cancellationToken: Token));
		Assert.Throws<ArgumentNullException>(() => host.Sftp.ReadDirectoryAsync(null!, Token));

		Assert.Empty(_gate.Calls);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MWSFTP-015")]
	public async Task ReadsAndWritesOfAnOpenFile_AskForTheOpenOnly(bool text)
	{
		await using MiddlewareHost host = await StartAsync();
		SshSftpOpenRequest request = new()
		{
			Access = SshSftpAccessModes.Read | SshSftpAccessModes.Write,
			Disposition = SshSftpOpenDisposition.OpenOrCreate,
			Options = text ? SshSftpOpenOptions.Text : SshSftpOpenOptions.None,
		};

		await using (ISshSftpFile file = await host.Sftp.OpenFileAsync("/file", request, Token))
		{
			for (int part = 0; part < 4; part++)
			{
				await file.WriteAsync(part * 5L, Encoding.UTF8.GetBytes("line\n"), Token);
			}

			byte[] buffer = new byte[64];

			for (int offset = 0; offset < 20; offset += 5)
			{
				_ = await file.ReadAsync(offset, buffer.AsMemory(0, 5), Token);
			}
		}

		Assert.Equal(SshSftpClientOperation.OpenForWriting, Assert.Single(_gate.Calls).Operation);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MWSFTP-017")]
	public async Task OtherRequestsOfAnOpenFile_AreAsked_WithItsPath(bool text)
	{
		await using MiddlewareHost host = await StartAsync();
		await File.WriteAllTextAsync(host.Remote("file"), "content", Token);
		DateTime written = File.GetLastWriteTimeUtc(host.Remote("file"));
		SshSftpOpenRequest request = Reading() with { Options = text ? SshSftpOpenOptions.Text : SshSftpOpenOptions.None };
		await using ISshSftpFile file = await host.Sftp.OpenFileAsync("/file", request, Token);
		_gate.Clear();
		_gate.Refuses = static _ => true;

		await RefusedAsync(async () => _ = await file.GetAttributesAsync(Token));
		await RefusedAsync(async () => await file.SetAttributesAsync(new SshSftpAttributes { Size = 0 }, Token));
		await RefusedAsync(async () => await file.LockAsync(0, 4, SshSftpLockModes.Write | SshSftpLockModes.Advisory, Token));
		await RefusedAsync(async () => await file.UnlockAsync(0, 4, Token));

		Assert.Equal(["ReadAttributes", "SetAttributes", "Lock", "Unlock"], _gate.Calls.Select(static call => call.Operation.ToString()));
		Assert.All(_gate.Calls, static call => Assert.Equal("/file", call.Path));
		Assert.Equal("content", await File.ReadAllTextAsync(host.Remote("file"), Token));
		Assert.Equal(written, File.GetLastWriteTimeUtc(host.Remote("file")));
	}

	[Fact]
	[Trait("Case", "TC-MWSFTP-016")]
	public async Task AMiddlewareOverTheBaseContext_SeesTheOperations()
	{
		List<SshClientContext> seen = [];
		await using MiddlewareHost host = await MiddlewareHost.StartAsync(
			builder => builder.AddMiddleware(MiddlewareOwner, "base", new Base(seen)),
			options: null,
			Token);
		await File.WriteAllTextAsync(host.Remote("file"), "content", Token);
		seen.Clear();

		await host.Sftp.RemoveFileAsync("/file", Token);

		SshSftpClientMiddlewareContext context = Assert.IsType<SshSftpClientMiddlewareContext>(Assert.Single(seen));
		Assert.Equal(SshSftpClientOperation.Remove, context.Operation);
		Assert.Equal("tester", context.Identity!.UserName);
	}

	private const string MiddlewareOwner = "tests";

	private static SshSftpOpenRequest Reading() => new() { Access = SshSftpAccessModes.Read, Disposition = SshSftpOpenDisposition.OpenExisting };

	private static SshSftpOpenRequest Writing() => new() { Access = SshSftpAccessModes.Write, Disposition = SshSftpOpenDisposition.OpenExisting };

	private static async Task RefusedAsync(Func<Task> operation)
	{
		SshSftpException refused = await Assert.ThrowsAsync<SshSftpException>(operation);
		Assert.Equal(SshSftpStatusCode.PermissionDenied, refused.Status);
		Assert.Equal("tests/sftp", Assert.IsType<SshClientMiddlewareRefusedException>(refused.InnerException).Middleware);
	}

	private Task<MiddlewareHost> StartAsync() => MiddlewareHost.StartAsync(builder => builder.AddMiddleware(MiddlewareOwner, "sftp", _gate), options: null, Token);

	private sealed class Base(List<SshClientContext> seen) : ISshClientMiddleware<SshClientContext>
	{
		public ValueTask InvokeAsync(SshClientContext context, SshMiddlewareNext<SshClientContext> next, CancellationToken cancellationToken = default)
		{
			seen.Add(context);

			return next(context, cancellationToken);
		}
	}
}
