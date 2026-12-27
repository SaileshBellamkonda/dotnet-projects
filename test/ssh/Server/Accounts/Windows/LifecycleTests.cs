// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Cryptography;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Server.Accounts.Root;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Tests of the end of the processes of a Windows login and of what its audit trail says.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(WindowsTests.PROGRAM_FOLDER)]
public sealed class WindowsLifecycleTests
{
	// A program that starts another, which outlives its own parent, and says both process ids.
	private const string HOLD =
		"powershell -NoProfile -NonInteractive -Command \"$p = Start-Process ping.exe -ArgumentList '-n','600','127.0.0.1' -NoNewWindow "
		+ "-PassThru; [Console]::Out.WriteLine('pids ' + $PID + ' ' + $p.Id); Start-Sleep 600\"";

	// Closing the connection, or the death of the process of the account, ends every program and unloads the profile.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-187")]
	[SupportedOSPlatform("windows")]
	public async Task End_OfALogin_LeavesNoProcessAndNoProfile(bool killed)
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		string sid = account.Account.Id;
		await using LoginServer server = await WindowsTests.StartServerAsync();
		ISshConnection connection = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);
		await using ISshRemoteProgram program = await server.ExplainedAsync(() => UserSessions.StartCommandAsync(connection, HOLD));
		int[] programs = await ProcessIdsAsync(program.Channel.Stream);
		int[] processes = ProcessesOf(account.Name, "GoldBull.Ssh.SeparationHost.exe");

		if (killed)
		{
			using Process user = Process.GetProcessById(Assert.Single(processes));
			user.Kill();
			await connection.Closed.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
		}
		else
		{
			await connection.DisposeAsync();
		}

		await WindowsTests.UntilAsync(() => programs.Concat(processes).All(Gone), "A process of the login still runs.");
		await WindowsTests.UntilAsync(() => !WindowsTests.ProfileLoaded(sid), "The profile stayed loaded.");
	}

	// The limit of an account counts its logins until their processes are gone.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-188")]
	[SupportedOSPlatform("windows")]
	public async Task Logins_OfOneAccount_AreBounded()
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		await using LoginServer server = await WindowsTests.StartServerAsync(static options => options.MaximumConnectionsPerAccount = 1);
		ISshConnection first = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);
		_ = await WindowsTests.OutputAsync(server, first, "whoami");

		_ = await Assert.ThrowsAnyAsync<SshException>(() => server.PasswordAsync(account.Name, account.Password));
		await first.DisposeAsync();

		ISshConnection? next = null;

		for (int i = 0; next is null && i < 100; i++)
		{
			try
			{
				next = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);
			}
			catch (SshException) when (i < 99)
			{
				await Task.Delay(200, TestContext.Current.CancellationToken);
			}
		}

		Assert.EndsWith(account.Name, (await WindowsTests.OutputAsync(server, next!, "whoami")).Trim(), StringComparison.OrdinalIgnoreCase);
	}

	// The trail names the account by its security identifier and says whether the system took a password.
	[Theory]
	[InlineData(true, "password")]
	[InlineData(false, "account-only")]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-189")]
	[SupportedOSPlatform("windows")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns the key it is given.")]
	public async Task Audit_Login_SaysWhoseAndHow(bool byPassword, string loginType)
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		WindowsTests.Authorize(account.MakeProfile(), key.PublicKey.Blob.Span);
		await using LoginServer server = await WindowsTests.StartServerAsync();

		_ = await (byPassword ? server.PasswordAsync(account.Name, account.Password) : server.KeyAsync(account.Name, key));

		SshAuditEvent passed = Assert.Single(
			server.Trail(),
			static one => one.Type == SshAuditEventTypes.AUTHENTICATION && one.Outcome == SshAuditOutcome.Success);
		Assert.Equal(account.Account.Id, passed.Properties["uid"]);
		Assert.Equal(loginType, passed.Properties["login-type"]);
	}

	private static async Task<int[]> ProcessIdsAsync(Stream output)
	{
		using StreamReader reader = new(output, leaveOpen: true);
		string? line;

		// What the program started writes to the same output, so its lines may come first.
		do
		{
			line = await reader.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(60));
			Assert.NotNull(line);
		}
		while (!line.StartsWith("pids ", StringComparison.Ordinal));

		return [.. line.Split(' ').Skip(1).Select(static id => int.Parse(id, CultureInfo.InvariantCulture))];
	}

	private static bool Gone(int id)
	{
		try
		{
			using Process process = Process.GetProcessById(id);

			return process.HasExited;
		}
		catch (ArgumentException)
		{
			return true;
		}
	}

	// The process ids of the program of the name that run as the account, asked of the system.
	private static int[] ProcessesOf(string account, string image)
	{
		ProcessStartInfo start = new(
			Path.Combine(Environment.SystemDirectory, "tasklist.exe"),
			["/fo", "csv", "/nh", "/fi", $"USERNAME eq {Environment.MachineName}\\{account}", "/fi", $"IMAGENAME eq {image}"])
		{
			RedirectStandardOutput = true,
		};
		using Process process = Process.Start(start)!;
		string listed = process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		Assert.True(process.ExitCode == 0, $"tasklist.exe failed with exit code {process.ExitCode}.");

		// "image","process id",...; a line that says nothing matched has no quote.
		return [.. listed.Split('\n', StringSplitOptions.RemoveEmptyEntries)
			.Where(static line => line.StartsWith('"'))
			.Select(static line => int.Parse(line.Split("\",\"")[1], CultureInfo.InvariantCulture))];
	}
}
