// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Separation.Protocol;
using GoldBull.Ssh.Server.Separation.Remote;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>The order in which the network process passes on what the monitor said.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DisconnectOrderTests
{
	/// <summary>TC-OPERATIONS-009: a disconnect behind an answer does not overtake it on the way to the client.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-OPERATIONS-009")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed below.")]
	public async Task Disconnect_BehindAnAnswer_WaitsUntilTheClientHasIt()
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(30));
		CancellationToken token = timeout.Token;
		(InMemoryCarrier network, InMemoryCarrier monitor) = InMemoryCarrier.CreatePair();
		await using (network)
		await using (monitor)
		{
			SshRemoteAuthority authority = new(network.Stream, new SshMonitorSettings());
			Conversation conversation = new();
			TaskCompletionSource told = new(TaskCreationOptions.RunContinuationsAsynchronously);
			authority.Disconnected = (_, _) => told.TrySetResult();
			Task reading = authority.RunAsync(token);
			Task authenticating = authority.AuthenticateAsync(conversation, loggedIn: null, token);

			SshMonitorMessage begin = await ReadAsync(monitor, token);
			await WriteAsync(monitor, new SshMonitorDone { Correlation = begin.Correlation }, token);
			SshMonitorMessage request = await ReadAsync(monitor, token);
			await WriteAsync(
				monitor,
				new SshMonitorAuthResult { Correlation = request.Correlation, Outcome = SshMonitorAuthOutcome.Failure, Methods = [] },
				token);
			await conversation.Sending.WaitAsync(token);
			await WriteAsync(monitor, new SshMonitorDisconnect { Reason = (uint)SshDisconnectReason.NoMoreAuthMethodsAvailable }, token);
			await monitor.CompleteWritesAsync(token);

			await Task.Delay(TimeSpan.FromMilliseconds(200), token);
			Assert.False(told.Task.IsCompleted);
			Assert.False(reading.IsCompleted);

			conversation.Sent.SetResult();

			await told.Task.WaitAsync(token);
			await reading.WaitAsync(token);
			await timeout.CancelAsync();
			_ = await Task.WhenAny(authenticating);
			authority.CloseLink();
		}
	}

	private static async Task<SshMonitorMessage> ReadAsync(InMemoryCarrier monitor, CancellationToken cancellationToken) =>
		(await SshMonitorCodec.ReadAsync(monitor.Stream, SshMonitorSender.NetworkProcess, cancellationToken))!;

	private static async Task WriteAsync(InMemoryCarrier monitor, SshMonitorMessage message, CancellationToken cancellationToken)
	{
		ArrayBufferWriter<byte> frame = new();
		SshMonitorCodec.Write(message, frame);
		await monitor.Stream.WriteAsync(frame.WrittenMemory, cancellationToken);
		await monitor.Stream.FlushAsync(cancellationToken);
	}

	// A client that asks once and takes the answer when the test says.
	private sealed class Conversation : ISshAuthorityConversation
	{
		private readonly TaskCompletionSource _sending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private bool _asked;

		public TaskCompletionSource Sent { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Sending => _sending.Task;

		public Task Closed { get; } = new TaskCompletionSource().Task;

		public ValueTask<string> AcceptServiceAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult("ssh-userauth");

		public async ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default)
		{
			if (_asked)
			{
				await Task.Delay(Timeout.Infinite, cancellationToken);
			}

			_asked = true;

			return SshAuthenticationMessages.Request(new SshAuthenticationRequest
			{
				UserName = "tester",
				ServiceName = "ssh-connection",
				MethodName = "none",
				MethodFields = default,
			});
		}

		public async ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
		{
			_ = _sending.TrySetResult();
			await Sent.Task.WaitAsync(cancellationToken);
		}

		public ValueTask DisconnectAsync(SshDisconnectReason reason, string? description = null, CancellationToken cancellationToken = default) =>
			ValueTask.CompletedTask;
	}
}
