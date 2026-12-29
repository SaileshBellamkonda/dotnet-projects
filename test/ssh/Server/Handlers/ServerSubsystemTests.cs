// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Handlers;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServerSubsystemTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ServerSubsystemTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SRVHANDLER-004")]
	public async Task Subsystem_ReadsToTheEndOfTheInputAndAnswersOnTheSameStream()
	{
		await using ServerHost host = await HandlerHost.StartAsync(
			Token,
			configure: builder => builder.ConfigureChannels(channels => channels.AddSubsystem(ServerHost.OWNER, new CountingSubsystem())));
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await using ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Subsystem(CountingSubsystem.NAME), Token));

		await channel.Stream.WriteAsync("hello "u8.ToArray(), Token);
		await channel.Stream.WriteAsync("there"u8.ToArray(), Token);
		await channel.CompleteWritesAsync(Token);
		using StreamReader reader = new(channel.Stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);

		Assert.Equal("11:hello there", await reader.ReadToEndAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-001")]
	public async Task Subsystem_IsToldTheUserAndHowTheyAuthenticated()
	{
		UserSubsystem subsystem = new();
		await using ServerHost host = await HandlerHost.StartAsync(
			Token,
			configure: builder => builder.ConfigureChannels(channels => channels.AddSubsystem(ServerHost.OWNER, subsystem)));
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await using ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Subsystem(UserSubsystem.NAME), Token));

		SshAuthenticatedUser? user = await subsystem.Told.Task.WaitAsync(Token);
		Assert.NotNull(user);
		Assert.Equal(ClientPeer.USER, user.UserName);
		Assert.Equal(["password"], user.Methods);
	}

	/// <summary>Keeps the user its request names.</summary>
	private sealed class UserSubsystem : ISshSubsystem
	{
		public const string NAME = "user@tests.invalid";

		public TaskCompletionSource<SshAuthenticatedUser?> Told { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public string Name => NAME;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			Told.TrySetResult((request as ISshServerSubsystemRequest)?.User);
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Reads its input to the end and writes its length and the input back.</summary>
	private sealed class CountingSubsystem : ISshSubsystem
	{
		public const string NAME = "count@tests.invalid";

		public string Name => NAME;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
			using MemoryStream input = new();
			await channel.Stream.CopyToAsync(input, cancellationToken).ConfigureAwait(false);
			byte[] answer = [.. Encoding.ASCII.GetBytes($"{input.Length}:"), .. input.ToArray()];
			await channel.Stream.WriteAsync(answer, cancellationToken).ConfigureAwait(false);
			await channel.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
