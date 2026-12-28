// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

using GoldBull.Ssh.Server.Separation.UserProcess;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>The X authority file of a forwarded display, and whose process a connection to the display is.</summary>
/// <remarks>
/// Specification: RFC 4254 section 6.3; the file format of the X authority file, as <c>XauWriteAuth</c> and
/// <c>XauGetBestAuthByAddr</c> of the X.Org library libXau define it.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UserAuthorityTests
{
	private const string PROTOCOL = "MIT-MAGIC-COOKIE-1";

	private static readonly byte[] Cookie = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 255];

	// The family for any address, then the address, the display number, the protocol and the cookie, each behind its
	// length; every number is two octets, the most significant first.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-199")]
	public void Entry_IsOneWildcardEntry()
	{
		byte[] expected =
		[
			0xFF, 0xFF,
			0, 0,
			0, 2, .. "10"u8,
			0, 18, .. "MIT-MAGIC-COOKIE-1"u8,
			0, 16, .. Cookie,
		];

		Assert.Equal(expected, SshUserAuthorityEntry.Encode("10", PROTOCOL, Cookie));
	}

	// What does not fit the two octets of a length, or is nothing, gives no file.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-199")]
	public void Entry_OfWhatCannotBeWritten_IsNone()
	{
		Assert.Null(SshUserAuthorityEntry.Encode("", PROTOCOL, Cookie));
		Assert.Null(SshUserAuthorityEntry.Encode("1a", PROTOCOL, Cookie));
		Assert.Null(SshUserAuthorityEntry.Encode("10", "", Cookie));
		Assert.Null(SshUserAuthorityEntry.Encode("10", PROTOCOL, []));
		Assert.Null(SshUserAuthorityEntry.Encode("10", PROTOCOL, new byte[ushort.MaxValue + 1]));
	}

	// The program of the X project reads the entry, and finds it for a display of the loopback address.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-200")]
	public async Task Entry_IsReadByXauth()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux() && File.Exists("/usr/bin/xauth"), "xauth is not installed.");
		string file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
		await File.WriteAllBytesAsync(file, SshUserAuthorityEntry.Encode("10", PROTOCOL, Cookie)!, TestContext.Current.CancellationToken);

		try
		{
			using Process process = Process.Start(new ProcessStartInfo("/usr/bin/xauth", ["-n", "-f", file, "list", "127.0.0.1:10"])
			{
				RedirectStandardOutput = true,
			})!;
			string listed = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);

			Assert.Contains(PROTOCOL, listed, StringComparison.Ordinal);
			Assert.Contains(Convert.ToHexStringLower(Cookie), listed, StringComparison.Ordinal);
		}
		finally
		{
			File.Delete(file);
		}
	}

	[Fact]
	[Trait("Case", "TC-ACCOUNTS-201")]
	[SupportedOSPlatform("windows")]
	public async Task File_OnWindows_IsTheAccountsAndTheSystemsAlone()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
		string? path = await SshUserAuthorityFile.WriteAsync(
			"", PROTOCOL, Convert.ToHexStringLower(Cookie), ["127.0.0.1:10", "unix:10"], TestContext.Current.CancellationToken);
		Assert.NotNull(path);
		DirectoryInfo folder = new(Path.GetDirectoryName(path)!);

		try
		{
			using WindowsIdentity current = WindowsIdentity.GetCurrent();
			SecurityIdentifier system = new(WellKnownSidType.LocalSystemSid, domainSid: null);
			DirectorySecurity security = folder.GetAccessControl();

			Assert.True(security.AreAccessRulesProtected);

			foreach (FileSystemAccessRule rule in security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
			{
				Assert.Contains((SecurityIdentifier)rule.IdentityReference, new[] { current.User!, system });
			}

			foreach (FileSystemAccessRule rule in new FileInfo(path).GetAccessControl()
				.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
			{
				Assert.Contains((SecurityIdentifier)rule.IdentityReference, new[] { current.User!, system });
			}

			Assert.Equal(SshUserAuthorityEntry.Encode("10", PROTOCOL, Cookie), await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
		}
		finally
		{
			await SshUserAuthorityFile.RemoveAsync(Task.FromResult<string?>(path));
		}

		folder.Refresh();
		Assert.False(folder.Exists);
	}

	[Fact]
	[Trait("Case", "TC-ACCOUNTS-202")]
	[SupportedOSPlatform("windows")]
	public async Task Peer_OfThisProcess_IsThisAccount()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
		CancellationToken token = TestContext.Current.CancellationToken;
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		IPEndPoint here = (IPEndPoint)listener.LocalEndpoint;
		using TcpClient client = new();
		await client.ConnectAsync(here, token);
		using TcpClient accepted = await listener.AcceptTcpClientAsync(token);
		IPEndPoint from = (IPEndPoint)accepted.Client.RemoteEndPoint!;
		using WindowsIdentity current = WindowsIdentity.GetCurrent();

		Assert.Equal(current.User, SshUserPeerOwner.OwnerOf(from, here));
		// No connection from that port to this other one.
		Assert.Null(SshUserPeerOwner.OwnerOf(from, new IPEndPoint(IPAddress.Loopback, here.Port == 1 ? 2 : 1)));
	}
}
