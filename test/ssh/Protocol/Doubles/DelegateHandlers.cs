// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A channel handler that refuses with the exception it is given.</summary>
internal sealed class RefusingChannelHandler(string channelType, Exception refusal) : ISshChannelHandler
{
	public string ChannelType => channelType;

	public ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) => ValueTask.FromException(refusal);
}

/// <summary>A channel request handler that counts its calls and answers with a delegate, by default success.</summary>
internal sealed class DelegateChannelRequestHandler(string requestName, Func<Task<bool>>? handle = null) : ISshChannelRequestHandler
{
	private int _calls;

	public string ChannelType => SshChannelTypes.SESSION;

	public string RequestName => requestName;

	public int Calls => Volatile.Read(ref _calls);

	public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _calls);

		return handle is null || await handle();
	}
}

/// <summary>A global request handler that answers with a delegate, by default success with the request's data.</summary>
internal sealed class DelegateGlobalRequestHandler(string requestName, Func<SshRequest, Task<SshRequestReply>>? handle = null) : ISshGlobalRequestHandler
{
	public string RequestName => requestName;

	public async ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
		handle is null ? new SshRequestReply(true, request.Data.ToArray()) : await handle(request);
}

/// <summary>A subsystem that sends back what it reads.</summary>
internal sealed class EchoSubsystem(string name) : ISshSubsystem
{
	public string Name => name;

	public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
	{
		ISshChannel channel = await request.AcceptAsync(cancellationToken);
		await channel.Stream.CopyToAsync(channel.Stream, cancellationToken);
	}
}

/// <summary>A protocol extension that announces a value.</summary>
internal sealed class AnnouncingExtension(string name, string value) : ISshExtension
{
	public string Name => name;

	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => Encoding.UTF8.GetBytes(value);
}
