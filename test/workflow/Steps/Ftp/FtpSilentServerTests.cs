// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.Ftp.Internal;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>
/// A server that stops answering, at every place where a step waits for it. The step ends by itself once the server has been silent for the
/// idle time, and a cancellation ends it at once.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class FtpSilentServerTests
{
	// Far above what a socket holds, so that an upload that is not taken stops
	private const int LARGE = 32 * 1024 * 1024;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public static TheoryData<string> Places =>
	[
		"greeting", "handshake", "implicit-handshake", "AUTH", "PASS", "CWD", "PASV", "MLSD", "listing", "listing-handshake", "data-handshake",
		"download", "upload", "STOR", "SIZE", "completion",
	];

	[Theory]
	[MemberData(nameof(Places))]
	public async Task AStepAgainstASilentServer_FailsByItself(string place)
	{
		await using FakeFtpsServer server = Server(place);
		using TemporaryFolder folder = new();
		using ServiceProvider provider = Services(server, folder, TimeSpan.FromSeconds(2));

		Func<Task> step = StepAsync(provider, folder, place, Token);
		Task running = step();
		await RequireEndAsync(running);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => running);
		Assert.True(server.FellSilent);
	}

	[Theory]
	[MemberData(nameof(Places))]
	public async Task AStepAgainstASilentServer_EndsWhenCancelled(string place)
	{
		await using FakeFtpsServer server = Server(place);
		using TemporaryFolder folder = new();

		// The time that the steps allow, so that only the cancellation can end it here
		using ServiceProvider provider = Services(server, folder, FtpSessionRules.Default.IdleTimeout);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task running = StepAsync(provider, folder, place, caller.Token)();
		Assert.NotSame(running, await Task.WhenAny(running, Task.Delay(TimeSpan.FromSeconds(1.5), Token)));
		Assert.True(server.FellSilent);
		await caller.CancelAsync();
		await RequireEndAsync(running);

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
	}

	// The idle time bounds silence, not a transfer: these take longer than it and keep moving
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ATransferThatIsSlowButMoves_Succeeds(bool upload)
	{
		await using FakeFtpsServer server = new() { PieceDelay = TimeSpan.FromMilliseconds(upload ? 100 : 500) };
		server.Files["/in/file"] = new byte[10 * FakeFtpsServer.PIECE_BYTES];
		using TemporaryFolder folder = new();
		using ServiceProvider provider = Services(server, folder, TimeSpan.FromSeconds(2));
		IFtpSteps steps = provider.Steps();
		string local = folder.PathOf("file");
		if (upload)
		{
			using FileStream content = File.Create(local);
			content.SetLength(LARGE);
		}

		long start = TimeProvider.System.GetTimestamp();
		FtpTransferResultV1 result = upload
			? await steps.UploadV1Async(new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/new", local), cancellationToken: Token)
			: await steps.DownloadV1Async(new FtpDownloadRequestV1(FtpStepsHost.NAME, "/in/file", local), cancellationToken: Token);

		Assert.Equal(upload ? LARGE : 10 * FakeFtpsServer.PIECE_BYTES, result.ByteCount);
		Assert.True(TimeProvider.System.GetElapsedTime(start) > TimeSpan.FromSeconds(3));
	}

	// Well above twice the idle time of two seconds and a goodbye that is not answered
	private static async Task RequireEndAsync(Task step)
		=> Assert.Same(step, await Task.WhenAny(step, Task.Delay(TimeSpan.FromSeconds(15), Token)));

	private static FakeFtpsServer Server(string place)
	{
		FakeFtpsServer server = new() { ImplicitTls = place == "implicit-handshake" };
		server.Files["/in/file"] = new byte[256 * 1024];
		switch (place)
		{
			case "implicit-handshake":
				server.SilentAt = "handshake";
				break;
			case "listing-handshake":
				server.SilentAt = "data-handshake";
				break;
			case "listing":
				server.Listing = async (data, token) =>
				{
					await data.WriteAsync("type=file;size=1; a\r\n"u8.ToArray(), token);
					await data.FlushAsync(token);
					await server.SilentAsync();
				};
				break;
			case "download" or "upload":
				server.SilentAfterBytes = 64 * 1024;
				break;
			default:
				server.SilentAt = place;
				break;
		}

		return server;
	}

	private static ServiceProvider Services(FakeFtpsServer server, TemporaryFolder folder, TimeSpan idle)
		=> FtpStepsHost.Services(
			server: null,
			options => options.AllowedRoots.Add(folder.Root),
			FtpStepsHost.Connection(
				("Host", "127.0.0.1"),
				("Port", server.Port.ToString(CultureInfo.InvariantCulture)),
				("Tls", server.ImplicitTls ? "Implicit" : "Explicit"),
				("CertificateThumbprint", server.Thumbprint)),
			rules: new FtpSessionRules { IdleTimeout = idle });

	// The step that waits at that place, ready to run
	private static Func<Task> StepAsync(IServiceProvider provider, TemporaryFolder folder, string place, CancellationToken cancellationToken)
	{
		IFtpSteps steps = provider.Steps();
		if (place is "CWD" or "MLSD" or "listing" or "listing-handshake")
		{
			return () => steps.ListV1Async(new FtpListRequestV1(FtpStepsHost.NAME, "/in"), cancellationToken: cancellationToken);
		}

		if (place is "download" or "PASV" or "data-handshake")
		{
			string target = folder.PathOf("got");
			return () => steps.DownloadV1Async(new FtpDownloadRequestV1(FtpStepsHost.NAME, "/in/file", target), cancellationToken: cancellationToken);
		}

		string source = folder.PathOf("source");
		using (FileStream content = File.Create(source))
		{
			content.SetLength(place == "upload" ? LARGE : 1024);
		}

		return () => steps.UploadV1Async(new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/new", source), cancellationToken: cancellationToken);
	}
}
