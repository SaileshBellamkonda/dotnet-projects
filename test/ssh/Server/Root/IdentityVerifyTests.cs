// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Root;

/// <summary>A network process that cannot prove its identity ends, and so does its connection.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
public sealed class IdentityVerifyTests
{
	private const string USER = "alice";

	// The exit code of a network process that could not take or prove the identity.
	private const int IDENTITY_REFUSED = 4;

	// The status of a thread that did all of it, as proc(5) writes it.
	private const string STATUS = "Name:\tx\nUid:\t999\t999\t999\t999\nGid:\t998\t998\t998\t998\nGroups:\t \n"
		+ "CapInh:\t0000000000000000\nCapPrm:\t0000000000000000\nCapEff:\t0000000000000000\nCapBnd:\t00000000a80425fb\n"
		+ "CapAmb:\t0000000000000000\nNoNewPrivs:\t1\n";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-SEPARATION-066: a thread that lacks one step of the change is told apart, and the step named.</summary>
	/// <param name="right">A line of a complete status.</param>
	/// <param name="wrong">What a skipped step leaves there.</param>
	/// <param name="field">The field that is named.</param>
	[Theory]
	[Trait("Case", "TC-SEPARATION-066")]
	[InlineData("Uid:\t999\t999\t999\t999", "Uid:\t999\t999\t0\t999", "Uid")]
	[InlineData("Gid:\t998\t998\t998\t998", "Gid:\t0\t0\t0\t0", "Gid")]
	[InlineData("Groups:\t ", "Groups:\t0 ", "Groups")]
	[InlineData("CapInh:\t0000000000000000", "CapInh:\t0000000000000001", "CapInh")]
	[InlineData("CapPrm:\t0000000000000000", "CapPrm:\t000001ffffffffff", "CapPrm")]
	[InlineData("CapEff:\t0000000000000000", "CapEff:\t0000000000000400", "CapEff")]
	[InlineData("CapAmb:\t0000000000000000", "CapAmb:\t0000000000000400", "CapAmb")]
	[InlineData("NoNewPrivs:\t1", "NoNewPrivs:\t0", "NoNewPrivs")]
	[InlineData("NoNewPrivs:\t1", "", "NoNewPrivs")]
	public void IdentityVerify_SkippedStep_IsNamed(string right, string wrong, string field)
	{
		SshLinuxAccount account = new(999, 998);

		// The bounding set of the status is full, and stays: the complete status passes with it.
		Assert.Null(SshLinuxIdentity.Difference(STATUS, account));
		Assert.Equal(field, SshLinuxIdentity.Difference(STATUS.Replace(right, wrong, StringComparison.Ordinal), account));
	}

	/// <summary>TC-SEPARATION-067: a process started without giving up new privileges ends before anything else.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-067")]
	public async Task IdentityVerify_StartedWithoutNoNewPrivileges_Exits()
	{
		RootSupport.SkipUnlessRoot();
		IReadOnlyList<string> arguments = SshNetworkArguments.Compose(
			new SshNetworkCommand(RootSupport.HostPath, []),
			SshNetworkArguments.CHECK,
			serverName: null,
			RootSupport.Account());

		// Not by the launcher, so the one step that it takes for the process is left out.
		Assert.Equal(IDENTITY_REFUSED, await RootSupport.RunAsync(RootSupport.HostPath, [.. arguments], Token));
	}

	/// <summary>TC-SEPARATION-068: a process that keeps a capability ends, which closes its connection and is audited.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-068")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The signer owns the key it is given.")]
	public async Task IdentityVerify_FailedCheck_ClosesTheConnectionAndIsAudited()
	{
		RootSupport.SkipUnlessRoot();
		// Every folder above the program of a server has to be root's.
		DirectoryInfo folder = new(RootSupport.FolderOfRoot());

		try
		{
			string flag = Path.Combine(folder.FullName, "keep-a-capability");
			string program = Path.Combine(folder.FullName, "network");

			// setpriv(1): an inheritable capability stays over the change of the user id.
			await File.WriteAllTextAsync(
				program,
				$"#!/bin/sh\n[ -e {flag} ] && exec setpriv --inh-caps=+chown {RootSupport.HostPath} \"$@\"\nexec {RootSupport.HostPath} \"$@\"\n",
				Token);
			File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			AuditRecorder audit = new();
			using SshEcdsaPrivateKey userKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
			MemoryKeyStore authorized = new MemoryKeyStore().With(USER, userKey.PublicKey);
			await using ServerHost host = await ServerHost.StartAsync(Token, builder =>
			{
				builder.WithKeys(authorized);
				builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "test", audit));
				_ = builder.Services.Configure<SshServerOptions>(static options => options.PumpInProcessCarriers = true);
				_ = builder.Services.PostConfigure<SshServerSeparationOptions>(options =>
				{
					options.Enabled = true;
					options.KeepsIdentity = false;
					options.Command = new SshNetworkCommand(program, []);
				});
			});
			await using StoreClient client = new(
				host.Listener,
				new MemoryKnownHosts(new SshKnownHost { HostName = "server.example", Port = 22, Kind = SshKnownHostKind.Trusted, Key = host.HostKey }));
			SshCredentialSet credentials = new() { Methods = [new SshPublicKeyAuthenticationMethod(userKey)] };
			await File.WriteAllTextAsync(flag, "", Token);

			_ = await Assert.ThrowsAnyAsync<Exception>(async () => await client.ConnectAsync(USER, credentials, Token));

			Stopwatch waited = Stopwatch.StartNew();

			while (!audit.Events.Any(static entry => entry.Action == "network-process-failed") && waited.Elapsed < TimeSpan.FromSeconds(30))
			{
				await Task.Delay(20, Token);
			}

			SshAuditEvent failed = Assert.Single(audit.Events, static entry => entry.Action == "network-process-failed");
			Assert.Equal(SshAuditOutcome.Failure, failed.Outcome);
			Assert.EndsWith("SshNetworkIdentityException", failed.Properties["error"], StringComparison.Ordinal);

			// The server itself is as it was.
			File.Delete(flag);
			await using ISshConnection connection = await client.ConnectAsync(USER, credentials, Token);
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}
}
