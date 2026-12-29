// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>A test server that serves every connect that arrives until it is disposed.</summary>
internal sealed class ServingServer : IAsyncDisposable
{
	private readonly CancellationTokenSource _stop = new();
	private readonly ConcurrentQueue<SshConnection> _connections = new();
	private readonly Task _serving;

	public ServingServer(Action<SshConnectionOptions>? configure = null)
	{
		Server = new TestServer { ConfigureConnection = configure };
		Connector = new SwitchingConnector(Server.Connector);
		_serving = ServeAsync();
	}

	public TestServer Server { get; }

	/// <summary>Gets the connector a client reaches this server through.</summary>
	public SwitchingConnector Connector { get; }

	/// <summary>Gets or sets how authentication messages are answered.</summary>
	public Func<SshAuthenticationRequest?, IReadOnlyList<SshMessage>> Answer { get; set; } = TestServer.AnswerPassword;

	/// <summary>Gets the connection that was served at a position, waiting for it.</summary>
	public async Task<SshConnection> ConnectionAsync(int index, CancellationToken cancellationToken)
	{
		while (_connections.Count <= index)
		{
			await Task.Delay(5, cancellationToken);
		}

		return _connections.ElementAt(index);
	}

	/// <summary>Ends every connection served so far.</summary>
	public async Task DropAsync()
	{
		foreach (SshConnection connection in _connections.ToArray())
		{
			await connection.DisposeAsync();
		}
	}

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync();
		await _serving;
		await Server.DisposeAsync();
		_stop.Dispose();
	}

	private async Task ServeAsync()
	{
		List<Task> connects = [];

		try
		{
			while (true)
			{
				InMemoryCarrier carrier = await Server.Connector.AcceptAsync(_stop.Token);
				connects.Add(ServeOneAsync(carrier));
			}
		}
		catch (OperationCanceledException)
		{
			await Task.WhenAll(connects);
		}
	}

	private async Task ServeOneAsync(InMemoryCarrier carrier)
	{
		try
		{
			_connections.Enqueue(await Server.ServeAsync(carrier, Answer, _stop.Token));
		}
		catch (Exception failure) when (failure is SshException or OperationCanceledException)
		{
			// The client gave up on this connect, which the tests judge on the client's side.
		}
	}
}
