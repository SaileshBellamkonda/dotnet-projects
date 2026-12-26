// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>The copying of a PAM helper between the server and the process of the account.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CarryTests
{
	/// <summary>TC-ACCOUNTS-098: a side that takes no more ends the copying.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-098")]
	public async Task Carry_ASideThatTakesNoMore_Ends()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");
		using Side server = new(sends: 1);
		using Side stopped = new(sends: 0);

		await SshLinuxUserProcess.CarryAsync(server, stopped, TimeSpan.FromMilliseconds(100))
			.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

		Assert.True(stopped.Written);
	}

	/// <summary>TC-ACCOUNTS-110: the helper is given the time that ending the process and closing the session take.</summary>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-110")]
	public void Carry_TimeToEnd_HoldsEveryStep()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");

		Assert.True(new SshLinuxPamHelper(null!).TimeToClose >= SshLinuxUserProcess.LongestEnd + SshLinuxPamHelper.CloseTime);
	}

	// Gives so many bytes and then nothing, and takes nothing that is written.
	private sealed class Side(int sends) : MemoryStream
	{
		private int _left = sends;

		public bool Written { get; private set; }

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (_left-- > 0)
			{
				return 1;
			}

			await Task.Delay(Timeout.Infinite, cancellationToken);

			return 0;
		}

		public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			Written = true;
			await Task.Delay(Timeout.Infinite, cancellationToken);
		}
	}
}
