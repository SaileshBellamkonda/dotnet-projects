// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Tests of the reading of login keys from a profile folder.</summary>
/// <remarks>
/// <para>
/// The checks of the path are tried on a folder of the tests, closed to others, with the user of the test run; the reading
/// as an account is tried as SYSTEM on a real profile.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WindowsKeyReaderTests
{
	private const string TEXT = ".ssh\\authorized_keys";

	// A share and a device are not on a drive of this computer.
	[Theory]
	[SupportedOSPlatform("windows")]
	[InlineData("C:\\Users\\a\\.ssh", true)]
	[InlineData("\\\\server\\share\\a", false)]
	[InlineData("\\\\?\\C:\\a", false)]
	[InlineData("C:a", false)]
	public void IsLocal_TakesPathsOfADrive(string path, bool local)
	{
		WindowsTests.SkipUnlessWindows();

		Assert.Equal(local, SshWindowsKeyFileAccess.IsLocal(path));
	}

	// The file of a folder that only its user changes is read; a name that is not there is no file.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	public async Task Open_ReadsTheFileAndGivesNothingForAMissingOne()
	{
		WindowsTests.SkipUnlessWindows();
		using Folder home = new();
		home.Write(TEXT, "content");

		Assert.Equal("content", await home.ReadAsync(TEXT));
		Assert.Null(await home.ReadAsync(".ssh\\none"));
		Assert.Null(await home.ReadAsync("none\\none"));
	}

	// A junction stands for a folder, a symbolic link for the file: both are reparse points and refused.
	[Theory]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Open_ThroughAReparsePoint_IsRefused(bool junction)
	{
		WindowsTests.SkipUnlessWindows();

		if (!junction)
		{
			// A symbolic link needs a privilege that SYSTEM holds.
			WindowsTests.SkipUnlessSystem();
		}

		using Folder home = new();
		home.Write("real\\authorized_keys", "content");

		if (junction)
		{
			WindowsTests.Run("cmd.exe", "/c", "mklink", "/J", home.At(".ssh"), home.At("real"));
		}
		else
		{
			_ = Directory.CreateDirectory(home.At(".ssh"));
			_ = File.CreateSymbolicLink(home.At(TEXT), home.At("real\\authorized_keys"));
		}

		await home.DemandRefusalAsync(TEXT, "reparse point");
	}

	// Anybody who may write the file, its folder or the profile folder could add a key.
	[Theory]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	[InlineData(TEXT)]
	[InlineData(".ssh")]
	[InlineData("")]
	public async Task Open_OfWhatOthersMayWrite_IsRefused(string open)
	{
		WindowsTests.SkipUnlessWindows();
		ArgumentNullException.ThrowIfNull(open);
		using Folder home = new();
		home.Write(TEXT, "content");
		WindowsTests.Run("icacls.exe", open.Length == 0 ? home.Path : home.At(open), "/grant", "*S-1-1-0:(W)");

		await home.DemandRefusalAsync(TEXT, "can be written by S-1-1-0");
	}

	// The owner of a file may change its list, so the file has to be the user's or the system's.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	public async Task Open_OfAFileOfAnotherAccount_IsRefused()
	{
		WindowsTests.SkipUnlessSystem();
		using Folder home = new();
		home.Write(TEXT, "content");
		WindowsTests.Run("icacls.exe", home.At(TEXT), "/setowner", "*S-1-5-19");

		await home.DemandRefusalAsync(TEXT, "belongs to S-1-5-19");
	}

	// The keys of the profile are read while acting as the account; an account that never logged on has none.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	public async Task Find_ReadsTheKeysOfTheProfile()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		SshOperatingSystemAccountOptions options = new();
		using SshWindowsKeyReader reader = new(new SshWindowsAccountProvider(options), options, audit: null, TimeProvider.System);
		Assert.Empty(await reader.FindAsync(account.Name, cancellationToken));

		string profile = account.MakeProfile();
		(string line, byte[] blob) = NewKey();
		_ = Directory.CreateDirectory(Path.Combine(profile, ".ssh"));
		await File.WriteAllTextAsync(Path.Combine(profile, TEXT), line, cancellationToken);

		SshAuthorizedKey key = Assert.Single(await reader.FindAsync(account.Name, cancellationToken));
		Assert.Equal(blob, key.Key.Blob.ToArray());

		// A file that others may write gives no key and fails the lookup.
		WindowsTests.Run("icacls.exe", Path.Combine(profile, TEXT), "/grant", "*S-1-1-0:(W)");
		SshKeyException refused = await Assert.ThrowsAsync<SshKeyException>(
			async () => await reader.FindAsync(account.Name, cancellationToken));
		Assert.Contains("can be written by S-1-1-0", refused.Message, StringComparison.Ordinal);
		Assert.Empty(await reader.FindAsync("gbssh-none", cancellationToken));
	}

	// An ECDSA public key as a line of the text file (RFC 5656 section 3.1).
	private static (string Line, byte[] Blob) NewKey()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		ECPoint q = key.ExportParameters(includePrivateParameters: false).Q;
		byte[] blob = [.. Field(Encoding.ASCII.GetBytes("ecdsa-sha2-nistp256")), .. Field("nistp256"u8), .. Field([4, .. q.X!, .. q.Y!])];

		return ($"ecdsa-sha2-nistp256 {Convert.ToBase64String(blob)} test\n", blob);

		static byte[] Field(ReadOnlySpan<byte> value)
		{
			byte[] field = new byte[sizeof(uint) + value.Length];
			BinaryPrimitives.WriteUInt32BigEndian(field, (uint)value.Length);
			value.CopyTo(field.AsSpan(sizeof(uint)));

			return field;
		}
	}

	// A profile folder of the tests: closed to all but the user of the run, the system and the administrators, and not below
	// the temporary folder, whose path may hold short names.
	[SupportedOSPlatform("windows")]
	private sealed class Folder : IDisposable
	{
		private readonly SecurityIdentifier _user;

		public Folder()
		{
			using WindowsIdentity identity = WindowsIdentity.GetCurrent();
			_user = identity.User!;
			Path = System.IO.Path.Combine(AppContext.BaseDirectory, "keys-" + Guid.NewGuid().ToString("N"));
			DirectorySecurity security = new();
			security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

			foreach (SecurityIdentifier allowed in (SecurityIdentifier[])[
				_user,
				new(WellKnownSidType.LocalSystemSid, null),
				new(WellKnownSidType.BuiltinAdministratorsSid, null)])
			{
				security.AddAccessRule(new FileSystemAccessRule(
					allowed,
					FileSystemRights.FullControl,
					InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
					PropagationFlags.None,
					AccessControlType.Allow));
			}

			FileSystemAclExtensions.Create(new DirectoryInfo(Path), security);
		}

		public string Path { get; }

		public string At(string relative) => System.IO.Path.Combine(Path, relative);

		public void Write(string relative, string content)
		{
			_ = Directory.CreateDirectory(System.IO.Path.GetDirectoryName(At(relative))!);
			File.WriteAllText(At(relative), content);
		}

		public async Task<string?> ReadAsync(string relative)
		{
			SshWindowsKeyFileAccess files = new(_user, Path, 1024);
			await using Stream? stream = await files.OpenReadAsync(At(relative), TestContext.Current.CancellationToken);

			if (stream is null)
			{
				return null;
			}

			using StreamReader reader = new(stream);

			return await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
		}

		public async Task DemandRefusalAsync(string relative, string reason)
		{
			SshKeyException refused = await Assert.ThrowsAsync<SshKeyException>(() => ReadAsync(relative));

			Assert.Contains(reason, refused.Message, StringComparison.Ordinal);
		}

		public void Dispose()
		{
			// A junction goes before what it points to.
			if (new DirectoryInfo(At(".ssh")) is { Exists: true, LinkTarget: not null } link)
			{
				link.Delete();
			}

			Directory.Delete(Path, recursive: true);
		}
	}
}
