// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Separation.Launch;

namespace GoldBull.Ssh.Server.Windows;

/// <summary>The message that hands a client to a network process, and its command line, without any Windows call.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HandoverFrameTests
{
	/// <summary>TC-WINDOWS-009: a handover of an unknown kind, a negative or oversized length or a short value is refused before anything is made of it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-WINDOWS-009")]
	public async Task Read_HostileFrame_IsRefused()
	{

		foreach ((int kind, int length) in new[] { (3, 0), (-1, 0), (1, -1), (1, 4097), (1, int.MaxValue), (2, 4) })
		{
			byte[] head = new byte[12];
			BinaryPrimitives.WriteInt32LittleEndian(head, kind);
			BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(8), length);
			using MemoryStream channel = new(head);

#pragma warning disable CA1416 // The refusal is plain code, which runs on every system.
			await Assert.ThrowsAsync<IOException>(() => SshWindowsHandover.ReadAsync(channel, TestContext.Current.CancellationToken));
		}

		using MemoryStream nothing = new(new byte[12]);
		Assert.Equal((null, null), await SshWindowsHandover.ReadAsync(nothing, TestContext.Current.CancellationToken));
#pragma warning restore CA1416
	}

	/// <summary>TC-WINDOWS-010: each argument is quoted as the C runtime reads it back, and the environment is sorted and ended.</summary>
	[Fact]
	[Trait("Case", "TC-WINDOWS-010")]
	public void Start_CommandLineAndEnvironment_AreQuoted()
	{

#pragma warning disable CA1416 // Both only build text.
		Assert.Equal(
			"\"C:\\Program Files\\a.exe\" \"\" \"a b\" \"q\\\"q\" \"end\\\\\"",
			SshWindowsProcessStart.CommandLine(@"C:\Program Files\a.exe", ["", "a b", "q\"q", "end\\"]));
		Assert.Equal("A=1\0b=2\0", SshWindowsProcessStart.EnvironmentBlock(["b=2", "A=1"]));
		Assert.Equal("\0", SshWindowsProcessStart.EnvironmentBlock([]));
#pragma warning restore CA1416
	}

	/// <summary>TC-WINDOWS-011: the arguments say when the restricted token is required.</summary>
	[Fact]
	[Trait("Case", "TC-WINDOWS-011")]
	public void Arguments_Restricted_RoundTrips()
	{

		IReadOnlyList<string> composed = SshNetworkArguments.Compose(
			new SshNetworkCommand("program", []), SshNetworkArguments.SERVE, serverName: null, account: null, restricted: true);

		Assert.True(SshNetworkArguments.Parse(composed)!.Restricted);
	}
}
