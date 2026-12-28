// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Separation.Remote;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>The credit of a stream over the monitor channel bounds what either end holds.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FlowTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public FlowTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	// With no credit left the sender waits, and sends again only what the other end has granted.
	[Fact]
	[Trait("Case", "TC-SEPARATION-012")]
	public async Task SendWindow_Spent_WaitsForCredit()
	{
		SshMonitorSendWindow window = new(8);
		int first = await window.TakeAsync(100, Token);
		ValueTask<int> second = window.TakeAsync(100, Token);

		bool waited = !second.IsCompleted;
		bool granted = window.Grant(3);

		Assert.Equal(8, first);
		Assert.True(waited);
		Assert.True(granted);
		Assert.Equal(3, await second);
	}

	// Credit for more than was sent is not taken.
	[Fact]
	[Trait("Case", "TC-SEPARATION-013")]
	public async Task SendWindow_CreditNeverSent_IsRefused()
	{
		SshMonitorSendWindow window = new(8);
		_ = await window.TakeAsync(2, Token);

		Assert.False(window.Grant(3));
		Assert.False(window.Grant(0));
		Assert.True(window.Grant(2));
	}

	// Closing the stream fails whoever waits for credit.
	[Fact]
	[Trait("Case", "TC-SEPARATION-012")]
	public async Task SendWindow_Closed_FailsTheWaiter()
	{
		SshMonitorSendWindow window = new(1);
		_ = await window.TakeAsync(1, Token);
		ValueTask<int> waiting = window.TakeAsync(1, Token);

		window.Close();

		_ = await Assert.ThrowsAsync<IOException>(async () => await waiting);
	}

	// Data beyond the window, or after the end, is refused.
	[Fact]
	[Trait("Case", "TC-SEPARATION-014")]
	public void ReceiveWindow_DataBeyondTheWindow_IsRefused()
	{
		using SshMonitorReceiveWindow full = new(4);
		using SshMonitorReceiveWindow ended = new(4);
		ended.Complete();

		Assert.True(full.Add([1, 2, 3, 4]));
		Assert.False(full.Add([5]));
		Assert.False(ended.Add([1]));
	}

	// Credit goes back once half of the window is read, and the end follows the data.
	[Fact]
	[Trait("Case", "TC-SEPARATION-015")]
	public async Task ReceiveWindow_Read_GivesCreditThenEnd()
	{
		using SshMonitorReceiveWindow window = new(8);
		_ = window.Add([1, 2, 3, 4, 5]);
		window.Complete();
		byte[] buffer = new byte[3];

		int first = await window.ReadAsync(buffer, Token);
		uint early = window.TakeCredit();
		int second = await window.ReadAsync(buffer, Token);
		uint later = window.TakeCredit();
		int end = await window.ReadAsync(buffer, Token);

		Assert.Equal(3, first);
		Assert.Equal(0U, early);
		Assert.Equal(2, second);
		Assert.Equal(5U, later);
		Assert.Equal(0, end);
	}

	// Each message of a byte would cost an array of its own if it were kept as it came.
	[Fact]
	[Trait("Case", "TC-SEPARATION-036")]
	public async Task ReceiveWindow_ManySmallMessages_AreHeldTogether()
	{
		using SshMonitorReceiveWindow window = new(64 * 1024);
		byte[] last = [2];

		for (int sent = 0; sent < 20_000; sent++)
		{
			Assert.True(window.Add([1]));
		}

		Assert.True(window.Add(last));
		window.Complete();
		byte[] buffer = new byte[30_000];

		int read = await window.ReadAsync(buffer, Token);

		Assert.Equal(20_001, read);
		Assert.Equal(2, buffer[20_000]);
		Assert.Equal([0], last);
	}
}
