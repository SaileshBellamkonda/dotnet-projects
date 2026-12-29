// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The settings of the RESTCONF protocol of a credential domain.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 sections 2, 3.1 and 5.2; the limits are none (GoldBull design).</para>
/// <para>
/// The options bind from a configuration section, for example <c>NetTiller:RestConf</c>; a credential domain (a keyed <see cref="INetTillerBuilder"/>) has options of its own. They are read each time they are used, so a change
/// applies without a restart.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class RestConfOptions
{
	/// <summary>The protocol key of RESTCONF: <c>restconf</c>.</summary>
	public const string PROTOCOL_KEY = "restconf";

	/// <summary>The port of RESTCONF over HTTPS: 443.</summary>
	public const int DEFAULT_PORT = 443;

	/// <summary>The default of <see cref="MaxResponseBytes"/>: 8 MiB.</summary>
	public const int DEFAULT_MAX_RESPONSE_BYTES = 8 * 1024 * 1024;

	/// <summary>The largest value <see cref="MaxResponseBytes"/> takes: 64 MiB.</summary>
	public const int MAX_RESPONSE_BYTES_CEILING = 64 * 1024 * 1024;

	/// <summary>Gets or sets the path of the RESTCONF root resource on the device.</summary>
	/// <value><see langword="null"/> by default, which means that the root is discovered.</value>
	/// <remarks>
	/// An absolute path that starts with one <c>/</c>, such as <c>/restconf</c>. It holds no scheme or host, because the device of the call names those, and no query, fragment, dot segment, percent sign, backslash, space or control character.
	/// </remarks>
	public string? RootPath { get; set; }

	/// <summary>Gets or sets the time one request may take.</summary>
	/// <value>30 seconds by default; more than zero and at most one hour.</value>
	public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the number of bytes of a response body that are read at most.</summary>
	/// <value><see cref="DEFAULT_MAX_RESPONSE_BYTES"/> by default; at least 1 and at most <see cref="MAX_RESPONSE_BYTES_CEILING"/>.</value>
	public int MaxResponseBytes { get; set; } = DEFAULT_MAX_RESPONSE_BYTES;

	/// <summary>Gets or sets the encoding that is used for a request that names none.</summary>
	/// <value><see cref="RestConfEncoding.Json"/> by default.</value>
	public RestConfEncoding PreferredEncoding { get; set; }

	/// <summary>Gets or sets a value indicating whether the proxy of the system is used.</summary>
	/// <value><see langword="false"/> by default: the device is reached directly.</value>
	public bool UseProxy { get; set; }

	/// <summary>Gets or sets a value indicating whether HTTP/2 is asked for.</summary>
	/// <value><see langword="false"/> by default: HTTP 1.1 is used. When <see langword="true"/>, a device that offers only HTTP 1.1 is still reached.</value>
	public bool AllowHttp2 { get; set; }

	/// <summary>Gets the operations that a caller may declare read-only with <see cref="RestConfRequest.AccessHint"/>.</summary>
	/// <value>Names of the form <c>module:operation</c>, compared as they are; empty by default, so that every operation invocation is a write.</value>
	/// <remarks>The specification cannot say that an operation changes nothing, so name one only when it is known to read. Such a call is judged by the policies as a read and is not asked about at the write gate.</remarks>
	public IList<string> ReadOnlyOperations { get; } = [];

	/// <summary>Gets or sets which credential of a call authenticates its requests.</summary>
	/// <value><see cref="RestConfAuthenticationMode.Auto"/> by default.</value>
	/// <remarks>
	/// The credentials are those of the target, of a credential provider or of the domain. A call whose credentials hold no secret of the mode fails before the device is connected. A client certificate comes from
	/// <c>ClientCertificatePem</c> and <c>ClientCertificateKeyPem</c>, one of which may hold both; its key stays in memory, except on Windows, whose TLS stack needs it in a user key file while the connection lives.
	/// </remarks>
	public RestConfAuthenticationMode AuthenticationMode { get; set; }

	/// <summary>Gets how the certificate of the server is trusted.</summary>
	/// <value>The TLS options.</value>
	public RestConfTlsOptions Tls { get; } = new();

	/// <summary>Gets the table that the detection of the device type reads: the name of a YANG module, and the device type of a device that has it.</summary>
	/// <value>Module names mapped to device types. It starts with the rows that the package ships, of which there are none.</value>
	/// <remarks>Module names are compared by their exact characters. A device whose library names no module of the table is detected as <c>endpoint_only</c>.</remarks>
	public IDictionary<string, string> DetectionModules { get; } = new Dictionary<string, string>(RestConfDetectionTable.Shipped, StringComparer.Ordinal);
}
