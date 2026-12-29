// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

// The hooks only serve experimental features, and an application has to have added one for any to run.
#pragma warning disable GBSSH007

namespace GoldBull.Ssh.Server.Hosting;

// What the hooks of one connection attached. A hook is a plug-in: what it throws ends its part and is reported, and
// changes nothing else of the connection.
// Specification: none (GoldBull design).
internal sealed class SshServerHookSessions(IReadOnlyList<ISshConnectionHookSession> sessions, Action<string> failed)
{
	public static SshServerHookSessions None { get; } = new([], static _ => { });

	// Asks each hook, and adds the global requests it answers to those of the connection.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A plug-in's failure ends its part only.")]
	public static SshServerHookSessions Attach(
		IEnumerable<Func<ISshConnectionHookSession?>> hooks,
		SshConnectionOptions options,
		Func<ISshGlobalRequestHandler, ISshGlobalRequestHandler> wrap,
		Action<string> failed)
	{
		List<ISshConnectionHookSession> attached = [];
		List<ISshGlobalRequestHandler> handlers = [.. options.GlobalRequestHandlers];
		HashSet<string> names = new(handlers.Select(static handler => handler.RequestName), StringComparer.Ordinal);

		foreach (Func<ISshConnectionHookSession?> hook in hooks)
		{
			try
			{
				if (hook() is not { } session)
				{
					continue;
				}

				ISshGlobalRequestHandler[] own = [.. session.GlobalRequestHandlers.Select(wrap)];

				// A second answer to one name would end the connection before it starts.
				if (own.Any(handler => names.Contains(handler.RequestName))
					|| own.DistinctBy(static handler => handler.RequestName, StringComparer.Ordinal).Count() != own.Length)
				{
					failed("a global request is answered already");

					continue;
				}

				names.UnionWith(own.Select(static handler => handler.RequestName));
				handlers.AddRange(own);
				attached.Add(session);
			}
			catch (Exception exception)
			{
				failed(exception.GetType().Name);
			}
		}

		options.GlobalRequestHandlers = handlers;

		return new SshServerHookSessions(attached, failed);
	}

	// Nobody waits for a hook but the teardown of the connection, which counts it as work of the connection.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The task that is started disposes it.")]
	public void Start(ISshConnection connection, SshServerWork work)
	{
		foreach (ISshConnectionHookSession session in sessions)
		{
			IDisposable running = work.Enter();
			_ = Task.Run(() => StartAsync(session, connection, running));
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A plug-in's failure ends its part only.")]
	private async Task StartAsync(ISshConnectionHookSession session, ISshConnection connection, IDisposable running)
	{
		using IDisposable held = running;
		using CancellationTokenSource ended = new();

		try
		{
			Task started = session.StartedAsync(connection, ended.Token).AsTask();

			if (await Task.WhenAny(started, connection.Closed).ConfigureAwait(false) != started)
			{
				await ended.CancelAsync().ConfigureAwait(false);
			}

			await started.ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (ended.IsCancellationRequested)
		{
			// The connection ended first.
		}
		catch (Exception exception)
		{
			failed(exception.GetType().Name);
		}
	}
}
