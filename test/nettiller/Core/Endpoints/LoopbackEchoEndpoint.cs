// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the fixture plays a protocol package of the experimental endpoint model
#pragma warning disable GBNP0005 // the neutral channel contract

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// A protocol that answers with what it is sent: the connect delegate returns an echo connection. It records what each connect was given, and it can be made to fail, to wait, or to answer with nothing.
/// </summary>
internal sealed class LoopbackEchoEndpoint
{
	/// <summary>The token that the requests of the fixture sign in with unless a test gives other credentials.</summary>
	internal const string TOKEN = "loopback-token";

	private readonly Lock _gate = new();

	private readonly List<DeviceEndpointConnectContext> _connects = [];

	private readonly List<LoopbackEchoConnection> _connections = [];

	private readonly Queue<Exception> _failures = new();

	/// <summary>Gets the order in which the connections and the transports of the fixture were closed.</summary>
	internal List<string> Closed { get; } = [];

	/// <summary>Gets or sets a value indicating whether the connections that carry a channel say that they are dead.</summary>
	internal bool CarrierIsDead { get; set; }

	/// <summary>Gets or sets what a connection does when it is closed, before it records the close.</summary>
	internal Func<ValueTask>? OnClose { get; set; }

	/// <summary>Gets or sets what the delegate returns instead of a connection, for a package that does not keep the contract.</summary>
	internal Func<DeviceEndpointConnection>? Answer { get; set; }

	internal IReadOnlyList<DeviceEndpointConnectContext> Connects
	{
		get
		{
			lock (_gate)
			{
				return [.. _connects];
			}
		}
	}

	internal IReadOnlyList<LoopbackEchoConnection> Connections
	{
		get
		{
			lock (_gate)
			{
				return [.. _connections];
			}
		}
	}

	internal static DeviceEndpointDescriptor Descriptor(string key = "echo") => new()
	{
		Key = key,
		DefaultPort = 7,
		AcceptedSecrets = TransportSecretKinds.Token,
	};

	/// <summary>Makes the next connects fail with <paramref name="failure"/>.</summary>
	internal void FailNext(Exception failure, int times = 1)
	{
		lock (_gate)
		{
			for (int count = 0; count < times; count++)
			{
				_failures.Enqueue(failure);
			}
		}
	}

	internal DeviceEndpointRequest Request(string host = "h.example.com", DeviceEndpointDescriptor? descriptor = null, DeviceCredentials? credentials = null) => new()
	{
		Target = new DeviceTarget(host) { Credentials = credentials ?? new DeviceCredentials { Token = TOKEN } },
		Descriptor = descriptor ?? Descriptor(),
		Connect = ConnectAsync,
	};

	internal ValueTask<DeviceEndpointConnection> ConnectAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		lock (_gate)
		{
			_connects.Add(context);
			if (_failures.TryDequeue(out Exception? failure))
			{
				return ValueTask.FromException<DeviceEndpointConnection>(failure);
			}

			if (Answer is { } answer)
			{
				return ValueTask.FromResult(answer());
			}

			LoopbackEchoConnection connection = new(this);
			_connections.Add(connection);
			return ValueTask.FromResult(new DeviceEndpointConnection(connection, new DeviceEndpointInfo { ServerIdentity = "echo/1" }));
		}
	}

	internal void NoteClosed(string what)
	{
		lock (_gate)
		{
			Closed.Add(what);
		}
	}
}

/// <summary>
/// The connection of the loopback echo protocol.
/// </summary>
internal sealed class LoopbackEchoConnection(LoopbackEchoEndpoint endpoint) : IAsyncDisposable
{
	private int _disposals;

	internal int Disposals => Volatile.Read(ref _disposals);

	internal static string Echo(string text) => text;

	public async ValueTask DisposeAsync()
	{
		_ = Interlocked.Increment(ref _disposals);
		if (endpoint.OnClose is { } close)
		{
			await close().ConfigureAwait(false);
		}

		endpoint.NoteClosed("connection");
	}
}
