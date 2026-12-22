// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Sessions;

/// <summary>A subsystem of a server as a stream of the client (RFC 4254 section 6.5).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class SubsystemStreamTests : IDisposable
{
	private const string NAME = "echo@goldbull.test";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly SshSessionClient _sessions = new();

	public SubsystemStreamTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-023")]
	public async Task Subsystem_CarriesBytesBothWays_AndTheEndOfInput()
	{
		ProgramDouble program = new() { Subsystems = [new EchoingSubsystem(NAME)] };
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token, program);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);

		await _sessions.StartSubsystemAsync(channel, NAME, Token);
		await channel.Stream.WriteAsync("ping"u8.ToArray(), Token);
		await channel.Stream.FlushAsync(Token);

		Assert.Equal("ping", await SessionFixture.ReadTextAsync(channel.Stream, "ping", Token));
		await channel.CompleteWritesAsync(Token);
		Assert.Equal(0, await channel.Stream.ReadAsync(new byte[1], Token));
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-024")]
	public async Task RefusedSubsystem_Fails()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);

		await Assert.ThrowsAnyAsync<SshException>(() => _sessions.StartSubsystemAsync(channel, NAME, Token).AsTask());
	}

	public void Dispose() => _timeout.Dispose();
}
