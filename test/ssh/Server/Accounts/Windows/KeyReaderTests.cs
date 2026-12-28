// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Keys;

using Microsoft.Extensions.DependencyInjection;

using Microsoft.Win32.SafeHandles;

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
[Collection(WindowsTests.PROGRAM_FOLDER)]
public sealed partial class WindowsKeyReaderTests
{
	private const string TEXT = ".ssh\\authorized_keys";

	// A share and a device are not on a drive of this computer.
	[Trait("Case", "TC-ACCOUNTS-171")]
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
	[Trait("Case", "TC-ACCOUNTS-172")]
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
	[Trait("Case", "TC-ACCOUNTS-173")]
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
	[Trait("Case", "TC-ACCOUNTS-174")]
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
	[Trait("Case", "TC-ACCOUNTS-175")]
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
	[Trait("Case", "TC-ACCOUNTS-176")]
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	public async Task Find_ReadsTheKeysOfTheProfile()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		SshOperatingSystemAccountOptions options = new();
		await using ServiceProvider services = WindowsTests.Services();
		using SshWindowsKeyReader reader = new(
			new SshWindowsAccountProvider(options),
			options,
			services.GetRequiredService<ISshHelperProcessLauncher>(),
			serverName: null,
			audit: null,
			TimeProvider.System);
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

	// The entry of the account in the library's file restricts the key of the text file however the client writes the name.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-178")]
	[SupportedOSPlatform("windows")]
	public async Task Find_WhateverNameIsTyped_AppliesTheEntryOfTheAccount()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		string profile = account.MakeProfile();
		(string line, byte[] blob) = NewKey();
		_ = Directory.CreateDirectory(Path.Combine(profile, ".ssh"));
		await File.WriteAllTextAsync(Path.Combine(profile, TEXT), line, cancellationToken);

		// Written apart and copied, so that the file in the profile has the list of the profile.
		using Folder apart = new();
		await new SshHomeAuthorizedKeysStore(_ => apart.Path).AddAsync(
			account.Name,
			new SshAuthorizedKey
			{
				Key = new SshPublicKey { KeyType = "ecdsa-sha2-nistp256", Blob = blob },
				Expires = DateTimeOffset.UtcNow.AddDays(-1),
			},
			cancellationToken);
		_ = Directory.CreateDirectory(Path.Combine(profile, ".goldbull-ssh"));
		await File.WriteAllBytesAsync(
			Path.Combine(profile, SshHomeAuthorizedKeysStore.KEYS_FILE),
			await File.ReadAllBytesAsync(apart.At(SshHomeAuthorizedKeysStore.KEYS_FILE), cancellationToken),
			cancellationToken);

		SshOperatingSystemAccountOptions options = new();
		await using ServiceProvider services = WindowsTests.Services();
		using SshWindowsKeyReader reader = new(
			new SshWindowsAccountProvider(options),
			options,
			services.GetRequiredService<ISshHelperProcessLauncher>(),
			serverName: null,
			audit: null,
			TimeProvider.System);

		foreach (string typed in (string[])[account.Name, account.Name.ToUpperInvariant(), Environment.MachineName + "\\" + account.Name])
		{
			IReadOnlyList<SshAuthorizedKey> found = await reader.FindAsync(typed, cancellationToken);
			Assert.True(found.Count == 0, $"'{typed}' got the key without its entry.");
		}
	}

	// A file whose owner holds a batch oplock and never gives it up is refused at once: no open waits for it.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-179")]
	[SupportedOSPlatform("windows")]
	public async Task Open_OfAFileUnderAnOplock_IsRefusedWithoutWaiting()
	{
		WindowsTests.SkipUnlessWindows();
		using Folder home = new();
		home.Write(TEXT, "content");
		using Oplock held = Oplock.Take(home.At(TEXT));

		Task refusal = Task.Run(() => home.DemandRefusalAsync(TEXT, "opportunistic lock"), TestContext.Current.CancellationToken);

		await refusal.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
	}

	// One account whose reads do not end leaves the places of the others.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-180")]
	[SupportedOSPlatform("windows")]
	public async Task Find_OfAnAccountWhoseReadsHang_LeavesTheOthersTheirPlaces()
	{
		WindowsTests.SkipUnlessWindows();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		SshOperatingSystemAccountOptions options = new()
		{
			MaximumKeyReaders = 2,
			MaximumKeyReadersPerAccount = 1,
			KeyReadTimeout = TimeSpan.FromSeconds(1),
		};
		TaskCompletionSource<IReadOnlyList<SshAuthorizedKey>> hung = new();
		int reads = 0;
		await using ServiceProvider services = WindowsTests.Services();
		ISshHelperProcessLauncher launcher = services.GetRequiredService<ISshHelperProcessLauncher>();
		using SshWindowsKeyReader reader = new(new Accounts(), options, launcher, serverName: null, audit: null, TimeProvider.System, account =>
		{
			if (account.Name == "alice")
			{
				_ = Interlocked.Increment(ref reads);

				return hung.Task;
			}

			return Task.FromResult<IReadOnlyList<SshAuthorizedKey>>([]);
		});

		for (int i = 0; i < 3; i++)
		{
			_ = await Assert.ThrowsAsync<SshKeyException>(async () => await reader.FindAsync("alice", cancellationToken));
		}

		Assert.Empty(await reader.FindAsync("bob", cancellationToken));
		Assert.Equal(1, Volatile.Read(ref reads));
		hung.SetResult([]);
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

	private sealed class Accounts : ISshAccountProvider
	{
		public ValueTask<SshAccount?> FindAsync(string userName, CancellationToken cancellationToken = default) => new(new SshAccount
		{
			Name = userName,
			Id = "S-1-5-21-1-2-3-" + (userName == "alice" ? "1001" : "1002"),
			HomeDirectory = "",
			Shell = "cmd.exe",
			Groups = [],
		});
	}

	// A batch oplock (FSCTL_REQUEST_BATCH_OPLOCK), whose break is never acknowledged; closing the handle ends it.
	[SupportedOSPlatform("windows")]
	private sealed partial class Oplock(SafeFileHandle file, nint overlapped) : IDisposable
	{
		private const uint REQUEST_BATCH_OPLOCK = 0x00090008;
		private const int PENDING = 997;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The handle belongs to the result; a failed assertion ends the test.")]
		public static Oplock Take(string path)
		{
			// FILE_FLAG_OVERLAPPED: the request stays pending for as long as the oplock is held.
			SafeFileHandle file = CreateFile(path, 0x80000000, 0x7, 0, 3, 0x40000000, 0);
			Assert.False(file.IsInvalid, $"CreateFile failed with error {Marshal.GetLastPInvokeError()}.");
			// OVERLAPPED, zeroed.
			nint overlapped = Marshal.AllocHGlobal(32);
			Marshal.Copy(new byte[32], 0, overlapped, 32);
			bool done = DeviceIoControl(file, REQUEST_BATCH_OPLOCK, 0, 0, 0, 0, 0, overlapped);
			int error = Marshal.GetLastPInvokeError();
			Assert.True(!done && error == PENDING, $"The oplock was not granted: error {error}.");

			return new Oplock(file, overlapped);
		}

		// The memory is not freed: the system writes into it when the handle closes, at a time of its own.
		public void Dispose()
		{
			_ = overlapped;
			file.Dispose();
		}

		[LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
		[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
		private static partial SafeFileHandle CreateFile(
			string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

		[LibraryImport("kernel32.dll", EntryPoint = "DeviceIoControl", SetLastError = true)]
		[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static partial bool DeviceIoControl(
			SafeFileHandle file, uint code, nint input, int inputLength, nint output, int outputLength, nint returned, nint overlapped);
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
