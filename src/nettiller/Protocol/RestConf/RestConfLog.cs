// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The log messages of the RESTCONF package (event ids 7200 to 7299). Every template is fixed text; the arguments are an endpoint, a method, a status, an enumeration or the name of a failure type.
/// </summary>
/// <remarks>
/// <para>
/// A message never holds the path, the query, a header or the body of a request or an answer, the text a device reports about an error, or a credential: a request carries those, and they can name data or secrets. The levels follow the SSH package: the steps of a connection and the
/// failures that are thrown to the caller, which owns reporting them, are Debug; what an operator has to see is a Warning.
/// </para>
/// <para>
/// The event ids 7200 to 7299 are the block that this package reserves for itself (<see cref="Block"/>), inside the ids that NetTiller keeps for packages. The tests of the package ask <see cref="LogEventBlocks.Check(string, LogEventRange)"/> whether the block is free and check every id of
/// the log messages against it, and a rule of the architecture tests checks that no other protocol package uses the block.
/// </para>
/// </remarks>
internal static partial class RestConfLog
{
	/// <summary>The owner of the block: the full name of this assembly, as the owner of every verb of the package is.</summary>
	internal const string OWNER = RestConfBuilderExtensions.OWNER;

	/// <summary>The first id of the block that this package reserves.</summary>
	internal const int FIRST = 7200;

	/// <summary>The last id of the block that this package reserves.</summary>
	internal const int LAST = 7299;

	/// <summary>The id of the message that tells the device offers no YANG library and no capability list.</summary>
	internal const int NO_CAPABILITIES = 7200;

	/// <summary>The id of the message that tells the YANG library could not be read, so the device type is unknown.</summary>
	internal const int DEVICE_TYPE_UNKNOWN = 7201;

	/// <summary>The id of the message that tells any certificate of the server is accepted.</summary>
	internal const int UNTRUSTED_CERTIFICATE_ACCEPTED = 7202;

	/// <summary>The id of the message that tells a connection is being opened.</summary>
	internal const int CONNECTION_OPENING = 7203;

	/// <summary>The id of the message that tells a connection was opened.</summary>
	internal const int CONNECTION_OPENED = 7204;

	/// <summary>The id of the message that tells opening a connection failed.</summary>
	internal const int CONNECT_FAILED = 7205;

	/// <summary>The id of the message that tells a request failed before the device answered it.</summary>
	internal const int REQUEST_FAILED = 7206;

	/// <summary>The id of the message that tells the device answered a request with an error status.</summary>
	internal const int REQUEST_REFUSED = 7207;

	/// <summary>The id of the message that tells the device answered with a redirect, which is not followed.</summary>
	internal const int REDIRECT_NOT_FOLLOWED = 7208;

	/// <summary>The id of the message that tells the answer of the device was longer than the limit.</summary>
	internal const int RESPONSE_LIMIT_EXCEEDED = 7209;

	/// <summary>Gets the block of the package: the area that names it and the ids that it owns.</summary>
	/// <value>The block that the package reserves with <see cref="LogEventBlocks.Check(string, LogEventRange)"/>.</value>
	internal static LogEventRange Block { get; } = new("Protocol (RESTCONF)", FIRST, LAST);

	/// <summary>Logs that the device offers no YANG library and no capability list, so the module set is empty.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(EventId = NO_CAPABILITIES, EventName = "RestConfNoCapabilities", Level = LogLevel.Information, Message = "The device offers no YANG library and no capability list; the module set is empty.")]
	internal static partial void NoCapabilities(ILogger logger);

	/// <summary>Logs that the YANG library of the device could not be read, so its type is unknown.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(EventId = DEVICE_TYPE_UNKNOWN, EventName = "RestConfDeviceTypeUnknown", Level = LogLevel.Warning, Message = "The YANG library of the device could not be read, so the device type is unknown.")]
	internal static partial void DeviceTypeUnknown(ILogger logger);

	/// <summary>Logs that any certificate of the server is accepted, because the options say so.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="endpoint">The identity of the endpoint.</param>
	[LoggerMessage(EventId = UNTRUSTED_CERTIFICATE_ACCEPTED, EventName = "RestConfUntrustedCertificateAccepted", Level = LogLevel.Warning, Message = "Any certificate of the RESTCONF server of {Endpoint} is accepted, because Tls.AllowUntrustedServerCertificate is set.")]
	internal static partial void UntrustedCertificateAccepted(ILogger logger, string endpoint);

	/// <summary>Logs that a connection is being opened.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="authentication">The configured way of authenticating, which names no credential.</param>
	[LoggerMessage(EventId = CONNECTION_OPENING, EventName = "RestConfConnectionOpening", Level = LogLevel.Debug, Message = "Opening a RESTCONF connection to {Host}:{Port}. Authentication={Authentication}.")]
	internal static partial void ConnectionOpening(ILogger logger, string host, int port, RestConfAuthenticationMode authentication);

	/// <summary>Logs that a connection was opened.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	[LoggerMessage(EventId = CONNECTION_OPENED, EventName = "RestConfConnectionOpened", Level = LogLevel.Debug, Message = "RESTCONF connection to {Host}:{Port} established.")]
	internal static partial void ConnectionOpened(ILogger logger, string host, int port);

	/// <summary>Logs that opening a connection failed (the failure is thrown to the caller, which owns reporting it).</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="outcome">The type name of the NetTiller exception that was thrown.</param>
	[LoggerMessage(EventId = CONNECT_FAILED, EventName = "RestConfConnectFailed", Level = LogLevel.Debug, Message = "Connecting to {Host}:{Port} over RESTCONF failed. Outcome={Outcome}.")]
	internal static partial void ConnectFailed(ILogger logger, string host, int port, string outcome);

	/// <summary>Logs that a request failed before the device answered it (the failure is thrown to the caller).</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="endpoint">The scheme, host and port of the device.</param>
	/// <param name="outcome">The type name of the NetTiller exception that was thrown.</param>
	[LoggerMessage(EventId = REQUEST_FAILED, EventName = "RestConfRequestFailed", Level = LogLevel.Debug, Message = "A RESTCONF request to {Endpoint} failed. Outcome={Outcome}.")]
	internal static partial void RequestFailed(ILogger logger, string endpoint, string outcome);

	/// <summary>Logs that the device answered a request with an error status (the error is thrown to the caller).</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="endpoint">The scheme, host and port of the device.</param>
	/// <param name="method">The HTTP method of the request.</param>
	/// <param name="status">The status of the answer.</param>
	[LoggerMessage(EventId = REQUEST_REFUSED, EventName = "RestConfRequestRefused", Level = LogLevel.Debug, Message = "The RESTCONF server {Endpoint} answered a {Method} request with status {Status}.")]
	internal static partial void RequestRefused(ILogger logger, string endpoint, string method, int status);

	/// <summary>Logs that the device answered with a redirect, which is not followed because it would carry the credential to another address.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="endpoint">The scheme, host and port of the device.</param>
	/// <param name="method">The HTTP method of the request.</param>
	/// <param name="status">The status of the answer.</param>
	[LoggerMessage(EventId = REDIRECT_NOT_FOLLOWED, EventName = "RestConfRedirectNotFollowed", Level = LogLevel.Warning, Message = "The RESTCONF server {Endpoint} answered a {Method} request with the redirect status {Status}, which is not followed; check RestConfOptions.RootPath.")]
	internal static partial void RedirectNotFollowed(ILogger logger, string endpoint, string method, int status);

	/// <summary>Logs that the answer of the device was longer than the limit and the rest of it was dropped.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="endpoint">The scheme, host and port of the device.</param>
	[LoggerMessage(EventId = RESPONSE_LIMIT_EXCEEDED, EventName = "RestConfResponseLimitExceeded", Level = LogLevel.Warning, Message = "The RESTCONF server {Endpoint} sent an answer over RestConfOptions.MaxResponseBytes; the rest of it was dropped.")]
	internal static partial void ResponseLimitExceeded(ILogger logger, string endpoint);
}
