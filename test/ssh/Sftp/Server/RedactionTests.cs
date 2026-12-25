// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>Neither what a file holds nor the password of a session reaches a log, span or metric of the server.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(TelemetryGroup.NAME)]
public sealed class RedactionTests : IDisposable
{
	private const string CONTENT = "canary-content-5503";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public RedactionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	// A file system of the application may say what it was handling in its error; the server reports the type alone.
	[Fact]
	[Trait("Case", "TC-SRVTEL-003")]
	public async Task TransfersAndTheirFailures_ReportNeitherContentNorPassword()
	{
		using TelemetryRecorder telemetry = new();
		using RecordingLoggerFactory log = new();
		MemoryFiles files = new();
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = files, Log = log });
		SftpClient client = await host.OpenAsync(Token);

		Assert.Equal(OK, await client.UploadAsync("a", Encoding.UTF8.GetBytes(CONTENT), Token));
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;
		Assert.Equal(DATA, (await client.ReadAsync(handle, 0, 1000, Token)).Type);
		files.Fail = call => call == "ReadAsync" ? new IOException($"Lost {CONTENT}.") : null;
		Assert.NotEqual(OK, (await client.ReadAsync(handle, 0, 1000, Token)).Status);
		files.Fail = _ => null;
		Assert.Equal(OK, (await client.HandleAsync(CLOSE, handle, Token)).Status);
		await client.DisposeAsync();

		while (telemetry.Stopped.Count < 2)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(5), Token);
		}

		string[] everything = [.. log.Entries, .. telemetry.Everything];
		Assert.Contains(log.Entries, static text => text.Contains(nameof(IOException), StringComparison.Ordinal));
		Assert.All(
			(string[])[CONTENT, SftpHost.PASSWORD],
			secret => Assert.DoesNotContain(everything, text => text.Contains(secret, StringComparison.OrdinalIgnoreCase)));
	}
}
