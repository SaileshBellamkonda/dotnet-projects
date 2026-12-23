// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// An agent: it holds private keys, signs with them for its clients and never hands them out.
/// </summary>
/// <remarks>
/// <para>
/// The key types of the registry parse the keys that clients add, and its signature algorithms decide what an RSA or a
/// DSA key signs with. Requests of one connection are answered in the order they arrive. A request that is not known or
/// cannot be done is answered with failure and the connection stays; a message longer than
/// <see cref="SshAgentOptions.MaximumMessageLength"/> or of length zero closes the connection. A key is disposed, which
/// clears its private part, when it is removed, when its lifetime ends and when the agent is disposed. The buffers that
/// held it are zeroed. A locked agent lists no key and signs nothing; adding fails and removing works. After a wrong
/// passphrase the next attempt waits one second longer for each failure in a row.
/// </para>
/// <para>
/// All members are safe to call from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 3, 5 and 10.
/// </para>
/// </remarks>
public sealed partial class SshAgent : IAsyncDisposable
{
	private readonly ISshRegistry _registry;
	private readonly ISshAgentConfirmation? _confirmation;
	private readonly Dictionary<string, ISshAgentExtension> _extensions = new(StringComparer.Ordinal);
	private readonly Dictionary<string, ISshAgentTokenProvider> _tokenProviders = new(StringComparer.Ordinal);
	private readonly int _maximumMessageLength;
	private readonly int _maximumConnections;
	private readonly ILogger _logger;
	private readonly IRedactorProvider _redactors;
	private readonly SshAgentKeys _keys;
	private readonly SshAgentPassphrase _passphrase;
	private readonly CancellationTokenSource _stop = new();
	private readonly Lock _gate = new();
	private readonly HashSet<Task> _served = [];
	private TaskCompletionSource? _disposal;

	/// <summary>Initializes a new instance of the <see cref="SshAgent"/> class with no key.</summary>
	/// <param name="registry">The key types and signature algorithms the agent works with.</param>
	/// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="registry"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when an extension name has no <c>@domain</c> part or two extensions have the same name.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of the settings is zero or less.</exception>
	public SshAgent(ISshRegistry registry, SshAgentOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(registry);
		options ??= new SshAgentOptions();
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumMessageLength);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumIdentities);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumConnections);

		foreach (ISshAgentExtension extension in options.Extensions)
		{
			int at = extension.Name.IndexOf('@', StringComparison.Ordinal);

			if (at <= 0 || at == extension.Name.Length - 1)
			{
				throw new ArgumentException($"The extension name '{extension.Name}' has no '@domain' part.", nameof(options));
			}

			if (!_extensions.TryAdd(extension.Name, extension))
			{
				throw new ArgumentException($"Two extensions have the name '{extension.Name}'.", nameof(options));
			}
		}

		foreach (ISshAgentTokenProvider provider in options.TokenProviders)
		{
			_tokenProviders[provider.Library] = provider;
		}

		_registry = registry;
		_confirmation = options.Confirmation;
		_maximumMessageLength = options.MaximumMessageLength;
		_maximumConnections = options.MaximumConnections;
		_logger = options.Logger ?? NullLogger.Instance;
		_redactors = options.Redactors ?? RedactorProvider.Default;
		_keys = new SshAgentKeys(
			options.TimeProvider,
			options.MaximumIdentities,
			options.MaximumMessageLength,
			failure => SshAgentLog.DisposalFailed(_logger, failure.GetType().Name));
		_passphrase = new SshAgentPassphrase(options.TimeProvider);
	}

	/// <summary>Serves one connection until the client ends it.</summary>
	/// <param name="connection">The connection, which the agent disposes when it has served it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task"/> that completes when the connection has ended, also when the agent closed it for a message it
	/// does not read or because it serves as many connections as it may.
	/// </returns>
	/// <exception cref="ObjectDisposedException">Thrown when the agent is disposed.</exception>
	public Task ServeAsync(ISshDuplex connection, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connection);
		TaskCompletionSource served = new(TaskCreationOptions.RunContinuationsAsynchronously);

		lock (_gate)
		{
			if (_disposal is null && _served.Count < _maximumConnections)
			{
				_ = _served.Add(served.Task);

				return ServeConnectionAsync(
					connection,
					served,
					CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token),
					cancellationToken);
			}
		}

		return RefuseAsync(connection);
	}

	/// <summary>Accepts the connections of an endpoint and serves them side by side.</summary>
	/// <param name="listener">The endpoint. The caller keeps owning it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the listener or the agent has been disposed.</returns>
	/// <exception cref="ObjectDisposedException">Thrown when the agent is disposed already.</exception>
	public async Task ServeAsync(ISshAgentListener listener, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(listener);
		CancellationTokenSource ending;

		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_disposal is not null, this);
			ending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
		}

		using (ending)
		{
			while (true)
			{
				ISshDuplex connection;

				try
				{
					connection = await listener.AcceptAsync(ending.Token).ConfigureAwait(false);
				}
				catch (ObjectDisposedException)
				{
					return;
				}
				catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
				{
					return;
				}

				// What ends a connection is its own matter; the agent keeps track of it until then.
				_ = ServeAsync(connection, cancellationToken);
			}
		}
	}

	/// <summary>Stops the agent: it closes its connections and disposes its keys.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when the keys are cleared.</returns>
	public async ValueTask DisposeAsync()
	{
		Task[] served;
		TaskCompletionSource disposal;
		bool first;

		lock (_gate)
		{
			first = _disposal is null;
			disposal = _disposal ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			served = [.. _served];
		}

		if (!first)
		{
			await disposal.Task.ConfigureAwait(false);

			return;
		}

		await _stop.CancelAsync().ConfigureAwait(false);
		await Task.WhenAll(served).ConfigureAwait(false);
		_ = await _keys.CloseAsync().ConfigureAwait(false);
		_passphrase.Dispose();
		_stop.Dispose();
		disposal.SetResult();
	}

	private async Task RefuseAsync(ISshDuplex connection)
	{
		bool disposed;

		lock (_gate)
		{
			disposed = _disposal is not null;
		}

		await connection.DisposeAsync().ConfigureAwait(false);
		ObjectDisposedException.ThrowIf(disposed, this);
		SshAgentLog.ConnectionRefused(_logger, _maximumConnections);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The token source is disposed when the connection ends.")]
	private async Task ServeConnectionAsync(
		ISshDuplex connection,
		TaskCompletionSource served,
		CancellationTokenSource ending,
		CancellationToken cancellationToken)
	{
		try
		{
			await using (connection.ConfigureAwait(false))
			{
				await AnswerRequestsAsync(connection.Stream, ending.Token).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is IOException or SshException or ObjectDisposedException)
		{
			// The connection was lost, which ends it like an end of file.
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// The agent stops.
		}
		finally
		{
			ending.Dispose();

			lock (_gate)
			{
				_ = _served.Remove(served.Task);
			}

			served.SetResult();
		}
	}

	private async Task AnswerRequestsAsync(Stream stream, CancellationToken cancellationToken)
	{
		while (await SshAgentFrames
			.ReadAsync(stream, _maximumMessageLength, length => SshAgentLog.MessageRefused(_logger, length), cancellationToken)
			.ConfigureAwait(false) is { } request)
		{
			try
			{
				byte[] reply = await AnswerAsync(request, cancellationToken).ConfigureAwait(false);
				await SshAgentFrames.WriteAsync(stream, reply, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				CryptographicOperations.ZeroMemory(request);
			}
		}
	}
}
