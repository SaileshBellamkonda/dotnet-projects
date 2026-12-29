// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Tunnels.X11.Doubles;

/// <summary>A shell that keeps each session it is started for and runs until the session ends.</summary>
internal sealed class ShellRecorder : ISshShellHandler
{
	private readonly System.Threading.Channels.Channel<ISshServerSession> _sessions =
		System.Threading.Channels.Channel.CreateUnbounded<ISshServerSession>();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program.")]
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default)
	{
		_sessions.Writer.TryWrite(session);

		return ValueTask.FromResult<ISshSessionProgram>(new Idle(session.Channel.Closed));
	}

	public ValueTask<ISshServerSession> SessionAsync(CancellationToken cancellationToken) => _sessions.Reader.ReadAsync(cancellationToken);

	private sealed class Idle(Task closed) : ISshSessionProgram
	{
		public Task<SshSessionExit> Completion { get; } = closed.ContinueWith(
			static _ => new SshSessionExit { ExitStatus = 0 },
			CancellationToken.None,
			TaskContinuationOptions.None,
			TaskScheduler.Default);

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}

/// <summary>Keeps everything that is logged, at every level.</summary>
internal sealed class LogRecorder : ILoggerFactory, ILogger
{
	public ConcurrentQueue<string> Lines { get; } = new();

	public ILogger CreateLogger(string categoryName) => this;

	public void AddProvider(ILoggerProvider provider)
	{
	}

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		string values = state is IReadOnlyList<KeyValuePair<string, object?>> pairs ? string.Join(' ', pairs.Select(static pair => pair.Value)) : string.Empty;
		Lines.Enqueue($"{eventId.Id} {formatter(state, exception)} {values} {exception}");
	}

	public void Dispose()
	{
	}
}

/// <summary>Keeps the text of every audit event.</summary>
internal sealed class AuditRecorder : ISshAuditSink
{
	public ConcurrentQueue<string> Events { get; } = new();

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		Events.Enqueue($"{auditEvent.Type} {auditEvent.Action} {auditEvent.Target} {auditEvent.Method} {string.Join(' ', auditEvent.Properties.Values)}");

		return ValueTask.CompletedTask;
	}
}
