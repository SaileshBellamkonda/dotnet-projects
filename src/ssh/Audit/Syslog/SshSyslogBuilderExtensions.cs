// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>
/// Adds syslog export to a client or a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 5424 section 6.
/// </para>
/// </remarks>
public static class SshSyslogBuilderExtensions
{
	/// <summary>Adds an exporter as the audit sink <see cref="SshSyslogExporter.SINK_NAME"/>.</summary>
	/// <remarks>
	/// <c>RemoveAuditSink</c> takes it out again. A host whose settings cannot be used, one without an enterprise number
	/// among them, does not start: making the sink throws <see cref="OptionsValidationException"/>.
	/// </remarks>
	/// <param name="scope">The governance scope of the builder.</param>
	/// <param name="owner">The name of the caller, under which the registrations are recorded.</param>
	/// <param name="configure">Sets the collector and the enterprise number.</param>
	/// <returns>The same scope.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshGovernanceBuilder AddSyslogExport(this ISshGovernanceBuilder scope, string owner, Action<SshSyslogOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentNullException.ThrowIfNull(configure);

		string name = scope.Name ?? Options.DefaultName;
		scope.Services.AddOptions<SshSyslogOptions>(name).Configure(configure);
		scope.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SshSyslogOptions>, SshSyslogOptionsValidator>(
			static _ => new SshSyslogOptionsValidator()));

		// The settings are checked when the sink is made, which the start-up check does: a removed sink checks nothing.
		return scope.AddAuditSink(
			owner,
			SshSyslogExporter.SINK_NAME,
			provider => new SshSyslogExporter(
				provider.GetRequiredService<IOptionsMonitor<SshSyslogOptions>>().Get(name),
				provider.GetService<ILoggerFactory>()));
	}
}
