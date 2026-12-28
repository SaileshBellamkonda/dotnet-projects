// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>What the server bounds around its key readers and the account database, with both stood in for.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
public sealed class KeyReaderStoreTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static SshOperatingSystemAccountOptions Options(int readers, int perAccount) => new()
	{
		MaximumKeyReaders = readers,
		MaximumKeyReadersPerAccount = perAccount,
		KeyReadTimeout = TimeSpan.FromSeconds(1),
	};

	/// <summary>TC-ACCOUNTS-041: a reader that does not end holds up neither its lookup nor the readers of others.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-041")]
	public async Task KeyReaderStore_ReaderThatDoesNotEnd_FreesItsPlace()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");
		ReaderDoubles doubles = new() { Hung = "alice" };
		using SshLinuxKeyReaderStore store = doubles.Store(Options(readers: 1, perAccount: 1));

		SshKeyException refused = await Assert.ThrowsAsync<SshKeyException>(async () => await store.FindAsync("alice", Token));
		IReadOnlyList<SshAuthorizedKey> others = await store.FindAsync("bob", Token);

		Assert.Contains("too long", refused.Message, StringComparison.Ordinal);
		_ = Assert.Single(others);
		Assert.True(doubles.Readers[0].Killed);
		Assert.False(doubles.Readers[0].Exited.IsCompleted);
	}

	/// <summary>TC-ACCOUNTS-042: one account has no more readers than its limit, counted until they are gone.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-042")]
	public async Task KeyReaderStore_ReadersOfOneAccount_AreBounded()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");
		ReaderDoubles doubles = new() { Hung = "alice" };
		using SshLinuxKeyReaderStore store = doubles.Store(Options(readers: 16, perAccount: 2));

		Task[] lookups = [.. Enumerable.Range(0, 5).Select(_ => store.FindAsync("alice", Token).AsTask())];
		_ = await Assert.ThrowsAsync<SshKeyException>(() => Task.WhenAll(lookups));
		Assert.All(lookups, static lookup => Assert.True(lookup.IsFaulted));
		Assert.Equal(2, doubles.Readers.Count);
		_ = Assert.Single(await store.FindAsync("bob", Token));

		doubles.Hung = null;
		doubles.Readers[0].End();

		_ = Assert.Single(await store.FindAsync("alice", Token));
	}

	/// <summary>TC-ACCOUNTS-043: a name without an account is read as the service account below <c>/</c> and gets nothing.</summary>
	/// <param name="refusal">What the reader answers in place of a key, or <see langword="null"/> for a key.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[Trait("Case", "TC-ACCOUNTS-043")]
	[InlineData(null)]
	[InlineData("'/.ssh' belongs to another user.")]
	public async Task KeyReaderStore_NameWithoutAccount_GetsNothing(string? refusal)
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");
		ReaderDoubles doubles = new() { Refusal = refusal };
		using SshLinuxKeyReaderStore store = doubles.Store(Options(readers: 4, perAccount: 4));

		Assert.Empty(await store.FindAsync("nobody-of-this-name", Token));
		Assert.Empty(await store.FindAsync("nobody-else", Token));

		Assert.Equal(2, doubles.Readers.Count);
		Assert.All(doubles.Readers, static reader => Assert.Equal((900u, "/"), (reader.Identity!.User, reader.Request!.HomeDirectory)));
		// The service account is asked for once.
		Assert.Equal(1, doubles.ServiceLookups);
	}

	/// <summary>TC-ACCOUNTS-044: a name service that does not answer holds a bounded number of calls.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-177")]
	public async Task KeyReaderStore_NameInAnotherSpelling_AsksForTheNameOfTheAccount()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");
		ReaderDoubles doubles = new();
		using SshLinuxKeyReaderStore store = doubles.Store(Options(readers: 1, perAccount: 1));

		_ = await store.FindAsync("ALICE", Token);

		// The reader looks the entries up by this name.
		Assert.Equal("alice", Assert.Single(doubles.Readers).Request?.Name);
	}

	[Fact]
	[Trait("Case", "TC-ACCOUNTS-044")]
	public async Task AccountLookups_NameServiceThatHangs_AreBounded()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");
		using ManualResetEventSlim answer = new();
		int called = 0;
		SshLinuxAccountProvider provider = new(
			new SshOperatingSystemAccountOptions { MaximumAccountLookups = 2 },
			name =>
			{
				_ = Interlocked.Increment(ref called);
				answer.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);

				return null;
			});
		using CancellationTokenSource gone = new(TimeSpan.FromMilliseconds(500));

		Task[] lookups = [.. Enumerable.Range(0, 8).Select(_ => provider.FindAsync("alice", gone.Token).AsTask())];
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.WhenAll(lookups));

		// Nobody waits any more, and the two calls still hold their places.
		using CancellationTokenSource second = new(TimeSpan.FromMilliseconds(200));
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await provider.FindAsync("alice", second.Token));
		Assert.Equal(2, Volatile.Read(ref called));

		answer.Set();

		Assert.Null(await provider.FindAsync("alice", Token));
		Assert.Equal(3, Volatile.Read(ref called));
	}
}
