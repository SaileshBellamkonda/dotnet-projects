// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4254 section 6.10.

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>What the client learns of how the subsystem ended.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SubsystemExitTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public SubsystemExitTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SFTPSRV-044")]
	public async Task InputThatEndsBetweenPackets_IsReportedWithStatusZero()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);
		SftpClient client = await host.OpenAsync(Token);

		await client.Channel.CompleteWritesAsync(Token);
		await client.ReadToCloseAsync(Token);
		await client.Channel.Closed.WaitAsync(Token);

		Assert.Equal(0U, Assert.Single(client.ExitReports));
	}

	[Theory]
	[InlineData(new byte[] { 0, 0 })]
	[InlineData(new byte[] { 0, 0, 0, 0 })]
	[Trait("Case", "TC-SFTPSRV-045")]
	public async Task InputThatCannotBeFollowed_IsNotReportedAsSuccess(byte[] last)
	{
		await using SftpHost host = await SftpHost.StartAsync(Token);
		SftpClient client = await host.OpenAsync(Token);

		await client.SendRawAsync(last, Token);
		await client.Channel.CompleteWritesAsync(Token);
		await client.ReadToCloseAsync(Token);
		await client.Channel.Closed.WaitAsync(Token);

		Assert.Empty(client.ExitReports);
	}
}
