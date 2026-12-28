// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Resume;
using GoldBull.Ssh.Resume.Server;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>
/// A shell of an account that is held outlives its connection in the process of the account, which ends once no session
/// needs it.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[Collection(nameof(KeyHomes))]
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ResumeProcessTests
{
	/// <summary>TC-ACCOUNTS-149: a held shell is attached again with its state, and no byte is lost.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-149")]
	public async Task ResumeProcess_HeldShell_IsAttachedWithItsState()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		PamSessions.Clear();
		await using LoginServer server = await StartAsync(TimeSpan.FromMinutes(5));
		await using ISshResumableSession session = await server.ResumableShellAsync(PamSessions.USER, PamSessions.PASSWORD);
		using StreamReader output = new(session.Stream, Encoding.UTF8, leaveOpen: true);

		await SendAsync(session, "kept=before; echo $$; seq 1 200000\n");
		string? shell = await LineAsync(output);
		Assert.Equal("1", await LineAsync(output));

		// In the middle of the output, so that what was on its way has to be sent again.
		server.Cut();
		await session.ResumeAsync(token);
		await SendAsync(session, "echo $kept $$ $(id -un)\n");

		for (int expected = 2; expected <= 200000; expected++)
		{
			Assert.Equal(expected.ToString(CultureInfo.InvariantCulture), await LineAsync(output));
		}

		Assert.Equal($"before {shell} {PamSessions.USER}", await LineAsync(output));

		// The session of the system is closed before the next test reads what was closed.
		await session.DisposeAsync();
		await server.StopAsync();
		await AllClosedAsync();
	}

	/// <summary>TC-ACCOUNTS-150: the process of the account ends once the time of its held session is over.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-150")]
	public async Task ResumeProcess_HeldTooLong_EndsTheProcessOfTheAccount()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		PamSessions.Clear();
		await using LoginServer server = await StartAsync(TimeSpan.FromSeconds(3));
		await using ISshResumableSession session = await server.ResumableShellAsync(PamSessions.USER, PamSessions.PASSWORD);
		using StreamReader output = new(session.Stream, Encoding.UTF8, leaveOpen: true);
		await SendAsync(session, "echo $PPID\n");
		string process = "/proc/" + await LineAsync(output);

		server.Cut();
		await Task.Delay(TimeSpan.FromSeconds(1), token);

		// Held: the connection is over and the process of the account is not.
		Assert.True(Directory.Exists(process));

		for (int tries = 0; tries < 400 && Directory.Exists(process); tries++)
		{
			await Task.Delay(50, token);
		}

		Assert.False(Directory.Exists(process));
		await AllClosedAsync();
	}

	// Each login has a session of the system of its own, the one that attached too.
	private static async Task AllClosedAsync()
	{
		while (PamSessions.Lines() is var lines
			&& lines.Count(static line => line.StartsWith("close_session", StringComparison.Ordinal))
				< lines.Count(static line => line.StartsWith("open_session", StringComparison.Ordinal)))
		{
			await Task.Delay(50, TestContext.Current.CancellationToken);
		}
	}

	private static Task<LoginServer> StartAsync(TimeSpan held) => LoginServer.StartAsync(
		more: builder =>
		{
			_ = builder.UseTerminalHandler("test");
			_ = builder.AddSessionResumeServer("test", options => options.HeldSessionLifetime = held);
		},
		childOptions: ["--resume"]);

	private static async Task SendAsync(ISshResumableSession session, string line)
	{
		await session.Stream.WriteAsync(Encoding.UTF8.GetBytes(line), TestContext.Current.CancellationToken);
		await session.Stream.FlushAsync(TestContext.Current.CancellationToken);
	}

	private static async Task<string?> LineAsync(StreamReader output) =>
		await output.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(60));
}
