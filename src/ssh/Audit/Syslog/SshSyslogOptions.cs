// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>
/// The settings of the syslog export.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 5424 section 6; RFC 5425 sections 4.1 to 4.3; RFC 5426 section 3.
/// </para>
/// </remarks>
public sealed class SshSyslogOptions
{
	/// <summary>Gets or sets the collector, a host name or an address.</summary>
	/// <value>Required. A name is what the certificate of the collector is checked against.</value>
	public string Host { get; set; } = string.Empty;

	/// <summary>Gets or sets the port of the collector.</summary>
	/// <value><see langword="null"/> is 6514 over TLS and 514 over UDP.</value>
	public int? Port { get; set; }

	/// <summary>Gets or sets how messages are sent.</summary>
	/// <value><see cref="SshSyslogTransportKind.Tls"/> by default.</value>
	public SshSyslogTransportKind Transport { get; set; }

	/// <summary>Gets or sets the facility.</summary>
	/// <value>0 to 23; 10, security and authorization messages, by default.</value>
	public int Facility { get; set; } = 10;

	/// <summary>Gets or sets the private enterprise number that names the structured data of this export.</summary>
	/// <value>Required: an export without one does not start. The libraries have no number of their own.</value>
	public int? EnterpriseNumber { get; set; }

	/// <summary>Gets or sets the host name of the messages.</summary>
	/// <value>The name of the machine by default; empty writes <c>-</c>.</value>
	public string HostName { get; set; } = Environment.MachineName;

	/// <summary>Gets or sets the application name of the messages.</summary>
	/// <value><c>goldbull-ssh</c> by default; empty writes <c>-</c>.</value>
	public string ApplicationName { get; set; } = "goldbull-ssh";

	/// <summary>Gets or sets the process identifier of the messages.</summary>
	/// <value>That of this process by default; empty writes <c>-</c>.</value>
	public string ProcessId { get; set; } = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);

	/// <summary>Gets or sets the longest message that is sent, in octets.</summary>
	/// <value><see langword="null"/> is 8192 over TLS and 1180 over UDP. Longer values are shortened to fit.</value>
	public int? MaximumMessageLength { get; set; }

	/// <summary>Gets the roots the certificate of the collector may chain to beside those of the system.</summary>
	/// <value>Empty by default.</value>
	public X509Certificate2Collection TrustedRoots { get; } = [];

	/// <summary>Gets the certificates of collectors that are accepted by their fingerprint, without a chain.</summary>
	/// <value>
	/// Empty by default. Each as <c>sha-1:E1:2D:...</c> or <c>sha-256:...</c>: the label of the hash, a colon and the
	/// hash of the DER certificate as upper case hexadecimal pairs with colons between.
	/// </value>
	public ICollection<string> CertificateFingerprints { get; } = [];

	/// <summary>Gets or sets the certificate this end authenticates with.</summary>
	/// <value><see langword="null"/> sends none.</value>
	public X509Certificate2? ClientCertificate { get; set; }

	/// <summary>Gets or sets how revocation is checked.</summary>
	/// <value><see cref="X509RevocationMode.Online"/> by default.</value>
	public X509RevocationMode RevocationMode { get; set; } = X509RevocationMode.Online;

	/// <summary>Gets or sets what connects the TLS transport to the collector, for a proxy or another carrier.</summary>
	/// <value><see langword="null"/> connects over TCP.</value>
	public ISshCarrierConnector? Connector { get; set; }

	/// <summary>Gets or sets how many messages the exporter keeps while it cannot send.</summary>
	/// <value>10000 by default, the one being sent included.</value>
	public int QueueCapacity { get; set; } = 10_000;

	/// <summary>Gets or sets the pause before the exporter connects again.</summary>
	/// <value>5 seconds by default.</value>
	public TimeSpan ReconnectDelay { get; set; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets or sets the clock of the pauses.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;
}
