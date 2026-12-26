// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>Who gets a place to check a password.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PamHelperSlotsTests
{
	/// <summary>TC-ACCOUNTS-075: an address holds no more than its share, and others pass it while it waits.</summary>
	/// <param name="first">An address.</param>
	/// <param name="same">Another that counts with it.</param>
	/// <param name="other">One that does not.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData("192.0.2.1", "::ffff:192.0.2.1", "192.0.2.2")]
	[InlineData("2001:db8::1", "2001:db8::ffff:ffff", "2001:db8:0:1::1")]
	[Trait("Case", "TC-ACCOUNTS-075")]
	public async Task Enter_AddressWithItsShare_WaitsAndIsPassed(string first, string same, string other)
	{
		SshPamHelperSlots slots = new(total: 3, perSource: 1);
		Action held = await slots.EnterAsync(From(first), TestContext.Current.CancellationToken);

		Task<Action> waiting = slots.EnterAsync(From(same), TestContext.Current.CancellationToken);
		Task<Action> passing = slots.EnterAsync(From(other), TestContext.Current.CancellationToken);

		Assert.True(passing.IsCompletedSuccessfully);
		Assert.False(waiting.IsCompleted);
		held();
		_ = await waiting;
	}

	/// <summary>TC-ACCOUNTS-076: who waits for a place is served in the order of arrival, and one that gives up leaves.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-076")]
	public async Task Enter_NoPlaceFree_ServesInOrder()
	{
		SshPamHelperSlots slots = new(total: 1, perSource: 1);
		Action held = await slots.EnterAsync(client: null, TestContext.Current.CancellationToken);
		using CancellationTokenSource givingUp = new();

		Task<Action> gone = slots.EnterAsync(From("192.0.2.1"), givingUp.Token);
		Task<Action> second = slots.EnterAsync(From("192.0.2.2"), TestContext.Current.CancellationToken);
		Task<Action> third = slots.EnterAsync(From("192.0.2.3"), TestContext.Current.CancellationToken);
		await givingUp.CancelAsync();
		held();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gone);
		Action next = await second;
		Assert.False(third.IsCompleted);
		next();
		_ = await third;
	}

	private static IPEndPoint From(string address) => new(IPAddress.Parse(address), 50000);
}
