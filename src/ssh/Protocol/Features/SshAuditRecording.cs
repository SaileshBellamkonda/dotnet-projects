// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Gives what a client or a server hands its audit events to.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshAuditRecording
{
	/// <summary>Gets what takes the audit events of the clients and servers of a name.</summary>
	/// <remarks>
	/// That is the <see cref="ISshAuditRecorder"/> registered under the name, such as the trail of the audit library.
	/// Where there is none, the events go straight to the sinks of the name, which are all told of each one; a sink that
	/// throws makes the recorder ask for a refusal.
	/// </remarks>
	/// <param name="provider">The services of the container.</param>
	/// <param name="name">The name of the builder, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The recorder, or <see langword="null"/> when nothing takes events.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="provider"/> is <see langword="null"/>.</exception>
	public static ISshAuditRecorder? GetSshAuditRecorder(this IServiceProvider provider, string? name = null)
	{
		ArgumentNullException.ThrowIfNull(provider);

		ISshAuditRecorder? registered = name is null
			? provider.GetService<ISshAuditRecorder>()
			: provider.GetKeyedService<ISshAuditRecorder>(name);

		if (registered is not null)
		{
			return registered;
		}

		IReadOnlyList<ISshAuditSink> sinks =
		[
			.. name is null ? provider.GetServices<ISshAuditSink>() : provider.GetKeyedServices<ISshAuditSink>(name),
		];

		return sinks.Count == 0 ? null : provider.GetService<SshDirectAuditRecorders>()?.Of(name, sinks, provider);
	}
}

// One recorder for each name, so that the clients and servers of one share its sequence numbers.
internal sealed class SshDirectAuditRecorders
{
	private readonly ConcurrentDictionary<string, SshDirectAuditRecorder> _recorders = new(StringComparer.Ordinal);

	public ISshAuditRecorder Of(string? name, IReadOnlyList<ISshAuditSink> sinks, IServiceProvider provider) =>
		_recorders.GetOrAdd(
			name ?? Options.DefaultName,
			static (_, given) => new SshDirectAuditRecorder(
				given.sinks,
				given.provider.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.Ssh.Protocol")),
			(sinks, provider));
}

// Hands each event to the sinks at once, without a queue or a chain.
internal sealed class SshDirectAuditRecorder(IReadOnlyList<ISshAuditSink> sinks, ILogger? logger) : ISshAuditRecorder
{
	private long _sequence;

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A sink is a plug-in; its failure asks for a refusal.")]
	public async ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(auditEvent);
		SshAuditEvent numbered = auditEvent with { Sequence = Interlocked.Increment(ref _sequence) };
		bool taken = true;

		foreach (ISshAuditSink sink in sinks)
		{
			try
			{
				await sink.WriteAsync(numbered, chain: null, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				SshAuditSinkLog.SinkFailed(logger, exception.GetType().Name);
				taken = false;
			}
		}

		return taken;
	}
}
