// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Keys;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>The environment of the programs of an account.</summary>
/// <remarks>Specification: RFC 4254 section 6.4.</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(nameof(KeyHomes))]
public sealed class EnvironmentTests
{
	/// <summary>TC-ACCOUNTS-092: a program gets the account's variables and nothing of the server's.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-092")]
	public async Task Environment_Program_HoldsTheAccountsAlone()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);

		Dictionary<string, string> variables = Parse(await UserSessions.OutputAsync(connection, "env"));

		Assert.Equal(KeyHomes.Home(PamSessions.USER), variables["HOME"]);
		Assert.Equal(PamSessions.USER, variables["USER"]);
		Assert.Equal(PamSessions.USER, variables["LOGNAME"]);
		Assert.Equal("/bin/sh", variables["SHELL"]);
		Assert.StartsWith("/usr/local/bin:/usr/bin:/bin", variables["PATH"], StringComparison.Ordinal);
		// The container and the server's processes have these; a program of an account has none of them.
		Assert.DoesNotContain(variables.Keys, static name => name.StartsWith("DOTNET", StringComparison.Ordinal) || name == "HOSTNAME");
	}

	/// <summary>TC-ACCOUNTS-093: a client sets neither who it is nor what a program loads.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-093")]
	public async Task Environment_Client_ReplacesNoIdentity()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);
		SshSessionRequest request = new()
		{
			Environment = new Dictionary<string, string>(StringComparer.Ordinal)
			{
				["HOME"] = "/tmp",
				["USER"] = "root",
				["PATH"] = "/tmp",
				["LD_PRELOAD"] = "/tmp/none.so",
				["GREETING"] = "hello",
			},
		};

		Dictionary<string, string> variables = Parse(await UserSessions.OutputAsync(connection, "env", request));

		Assert.Equal(KeyHomes.Home(PamSessions.USER), variables["HOME"]);
		Assert.Equal(PamSessions.USER, variables["USER"]);
		Assert.NotEqual("/tmp", variables["PATH"]);
		Assert.False(variables.ContainsKey("LD_PRELOAD"));
		Assert.Equal("hello", variables["GREETING"]);
	}

	/// <summary>TC-ACCOUNTS-094: the command of a key runs in place of the client's, which is told to it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-094")]
	public async Task Environment_CommandOfAKey_IsToldTheOriginal()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(PamSessions.USER);
		using System.Security.Cryptography.ECDsa pair =
			System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey key = new(pair);
		_ = KeyHomes.Write(
			PamSessions.USER,
			".ssh/authorized_keys",
			$"command=\"echo $(id -un) asked $SSH_ORIGINAL_COMMAND\" {KeyHomes.TYPE} {Convert.ToBase64String(key.PublicKey.Blob.Span)}\n");

		try
		{
			await using LoginServer server = await UserSessions.StartAsync();
			ISshConnection connection = (ISshConnection)await server.KeyAsync(PamSessions.USER, key);

			Assert.Equal(PamSessions.USER + " asked rm -r all\n", await UserSessions.OutputAsync(connection, "rm -r all"));
		}
		finally
		{
			KeyHomes.Reset(PamSessions.USER);
		}
	}

	private static Dictionary<string, string> Parse(string output) =>
		output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
			.Select(static line => line.Split('=', 2))
			.Where(static pair => pair.Length == 2)
			.ToDictionary(static pair => pair[0], static pair => pair[1], StringComparer.Ordinal);
}
