// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Sftp.Models;

namespace GoldBull.Ssh.Sftp.Client.Middleware;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpTransferMiddlewareTests : IDisposable
{
	// Longer than one request, so that a file takes several packets.
	private const int LENGTH = 100_000;

	private static readonly string[] _names = ["first", "refused", "third"];

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly SftpGate _gate = new();

	public SftpTransferMiddlewareTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(60));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MWSFTP-013")]
	public async Task ARefusedTransfer_MovesNoData(bool resume)
	{
		await using MiddlewareHost host = await StartAsync(cancellationToken: Token);
		await File.WriteAllBytesAsync(host.Remote("there"), new byte[LENGTH], Token);
		_gate.Refuses = static _ => true;
		SshSftpTransferOptions options = new() { Resume = resume };
		await using MemoryStream source = new(new byte[LENGTH]);
		await using MemoryStream destination = new();

		await RefusedAsync(async token => _ = await host.Sftp.UploadAsync(source, "/new", options, cancellationToken: token), Token);
		await RefusedAsync(async token => _ = await host.Sftp.DownloadAsync("/there", destination, options, cancellationToken: token), Token);

		Assert.Equal(0, source.Position);
		Assert.Equal(0, destination.Length);
		Assert.False(File.Exists(host.Remote("new")));
		Assert.Empty(host.Asked);
		Assert.Equal(
			[SshSftpClientOperation.OpenForWriting, SshSftpClientOperation.OpenForReading],
			_gate.Calls.Select(static call => call.Operation));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MWSFTP-014")]
	public async Task AFolderUpload_AsksOnceForEachFile_AndSendsNothingOfARefusedOne(bool resume)
	{
		await using MiddlewareHost host = await StartAsync(cancellationToken: Token);
		string local = Fill(host.Local);
		SshSftpTransferOptions options = new() { Resume = resume, MaximumParallelFiles = 3 };

		await host.Sftp.UploadDirectoryAsync(local, "/all", options, cancellationToken: Token);
		await host.Sftp.UploadDirectoryAsync(local, "/all", options, cancellationToken: Token);

		Assert.All(_names, name => Assert.Equal(2, Calls(SshSftpClientOperation.OpenForWriting, "/all/" + name)));
		_gate.Clear();
		_gate.Refuses = static call => call.Operation == SshSftpClientOperation.OpenForWriting && call.Path!.EndsWith("/refused", StringComparison.Ordinal);

		await RefusedAsync(async token => await host.Sftp.UploadDirectoryAsync(local, "/some", options, cancellationToken: token), Token);

		Assert.Equal(1, Calls(SshSftpClientOperation.OpenForWriting, "/some/refused"));
		Assert.False(File.Exists(host.Remote("some/refused")));
		Assert.DoesNotContain(Directory.GetFiles(host.Remote("some")), static file => file.Contains("refused", StringComparison.Ordinal));
		Assert.DoesNotContain(host.Asked, static asked => asked.Contains("some/refused", StringComparison.Ordinal) || asked.Contains(".refused", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MWSFTP-014")]
	public async Task AFolderDownload_AsksOnceForEachFile_AndReadsNothingOfARefusedOne(bool resume)
	{
		await using MiddlewareHost host = await StartAsync(cancellationToken: Token);
		_ = Fill(host.Root);
		SshSftpTransferOptions options = new() { Resume = resume, MaximumParallelFiles = 3 };
		string all = Path.Combine(host.Local, "all");

		await host.Sftp.DownloadDirectoryAsync("/files", all, options, cancellationToken: Token);
		await host.Sftp.DownloadDirectoryAsync("/files", all, options, cancellationToken: Token);

		Assert.All(_names, name => Assert.Equal(2, Calls(SshSftpClientOperation.OpenForReading, "/files/" + name)));
		_gate.Clear();
		_gate.Refuses = static call => call.Operation == SshSftpClientOperation.OpenForReading && call.Path!.EndsWith("/refused", StringComparison.Ordinal);
		string some = Path.Combine(host.Local, "some");
		int before = host.Asked.Count;

		await RefusedAsync(async token => await host.Sftp.DownloadDirectoryAsync("/files", some, options, cancellationToken: token), Token);

		Assert.Equal(1, Calls(SshSftpClientOperation.OpenForReading, "/files/refused"));
		Assert.DoesNotContain(Directory.GetFiles(some), static file => file.Contains("refused", StringComparison.Ordinal));
		Assert.DoesNotContain(host.Asked.Skip(before), static asked => asked.EndsWith("/refused", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(SshSftpClientOperation.Rename)]
	[InlineData(SshSftpClientOperation.Remove)]
	[Trait("Case", "TC-MWSFTP-014")]
	public async Task ARefusedStepOfAReplacement_KeepsWhatWasThere(SshSftpClientOperation refused)
	{
		// Versions 3 and 4 cannot rename onto a name that is there, so it is removed first.
		await using MiddlewareHost host = await StartAsync(static options => options.MaximumVersion = 3, cancellationToken: Token);
		string local = Path.Combine(host.Local, "one");
		_ = Directory.CreateDirectory(local);
		await File.WriteAllTextAsync(Path.Combine(local, "file"), "new", Token);
		_ = Directory.CreateDirectory(host.Remote("one"));
		await File.WriteAllTextAsync(host.Remote("one/file"), "old", Token);
		_gate.Refuses = call => call.Operation == refused;

		_ = await Assert.ThrowsAsync<SshSftpTransferException>(async () => await host.Sftp.UploadDirectoryAsync(local, "/one", cancellationToken: Token));

		Assert.Equal("old", await File.ReadAllTextAsync(host.Remote("one/file"), Token));
	}

	[Fact]
	[Trait("Case", "TC-MWSFTP-014")]
	public async Task AReplacement_AsksAboutTheRemovalOnce()
	{
		await using MiddlewareHost host = await StartAsync(static options => options.MaximumVersion = 3, cancellationToken: Token);
		string local = Path.Combine(host.Local, "one");
		_ = Directory.CreateDirectory(local);
		await File.WriteAllTextAsync(Path.Combine(local, "file"), "new", Token);
		_ = Directory.CreateDirectory(host.Remote("one"));
		await File.WriteAllTextAsync(host.Remote("one/file"), "old", Token);

		await host.Sftp.UploadDirectoryAsync(local, "/one", cancellationToken: Token);

		Assert.Equal("new", await File.ReadAllTextAsync(host.Remote("one/file"), Token));
		Assert.Equal(1, Calls(SshSftpClientOperation.Remove, "/one/file"));
		Assert.Single(_gate.Calls, static call => call.Operation == SshSftpClientOperation.Rename);
	}

	private static string Fill(string root)
	{
		string folder = Path.Combine(root, "files");
		_ = Directory.CreateDirectory(folder);

		foreach (string name in _names)
		{
			File.WriteAllBytes(Path.Combine(folder, name), new byte[LENGTH]);
		}

		return folder;
	}

	private static async Task RefusedAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default)
	{
		SshSftpTransferException failed = await Assert.ThrowsAsync<SshSftpTransferException>(() => operation(cancellationToken));
		SshSftpException refused = Assert.IsType<SshSftpException>(failed.InnerException);
		Assert.Equal(SshSftpStatusCode.PermissionDenied, refused.Status);
		_ = Assert.IsType<SshClientMiddlewareRefusedException>(refused.InnerException);
	}

	private int Calls(SshSftpClientOperation operation, string path) => _gate.Calls.Count(call => call.Operation == operation && call.Path == path);

	private Task<MiddlewareHost> StartAsync(Action<SshSftpClientOptions>? options = null, CancellationToken cancellationToken = default) =>
		MiddlewareHost.StartAsync(builder => builder.AddMiddleware("tests", "sftp", _gate), options, cancellationToken);
}
