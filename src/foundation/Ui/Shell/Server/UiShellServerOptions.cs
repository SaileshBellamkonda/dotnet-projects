// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The timings of the server half of the shell. The defaults suit most applications.
/// </summary>
/// <remarks>
/// <para>
/// Who the users are and how they sign in comes from configuration instead; see
/// <see cref="UiShellServerHostApplicationBuilderExtensions.AddUiShellServer"/>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// builder.Services.Configure&lt;UiShellServerOptions&gt;(o => o.SessionIdleTimeout = TimeSpan.FromHours(1));
/// </code>
/// </example>
public sealed class UiShellServerOptions
{
	/// <summary>
	/// Gets or sets how long a sign-in survives without being used.
	/// </summary>
	/// <value>
	/// A positive duration; eight hours by default. It is the lifetime of the sign-in cookie, renewed while it is used,
	/// and of the tokens the server keeps for that cookie.
	/// </value>
	/// <remarks>A request of the browser and a call for a token count as use; a stream that merely stays open does not.</remarks>
	public TimeSpan SessionIdleTimeout { get; set; } = TimeSpan.FromHours(8);

	/// <summary>
	/// Gets or sets how long a sign-in lasts at most, however much it is used.
	/// </summary>
	/// <value>A positive duration, counted from signing in; eight hours by default.</value>
	/// <remarks>
	/// Neither the renewal of the cookie nor the activity of a circuit extends it. Afterwards the user signs in again; an
	/// identity provider that still has a session of its own may do that without asking for the password.
	/// </remarks>
	public TimeSpan SessionMaximumLifetime { get; set; } = TimeSpan.FromHours(8);

	/// <summary>
	/// Gets or sets how often an open Blazor Server circuit checks that its sign-in still exists.
	/// </summary>
	/// <value>A positive duration; one minute by default.</value>
	/// <remarks>
	/// A sign-in that this server ends turns its circuits anonymous at once; the check is a second line. With a session
	/// persistence the interval is also how often a node writes the use of a sign-in and compares it with what the other nodes
	/// wrote, so a sign-in that another node ended stops here within this interval.
	/// </remarks>
	public TimeSpan SessionRevalidationInterval { get; set; } = TimeSpan.FromMinutes(1);

	/// <summary>
	/// Gets or sets how long a forwarded call may be idle before the forwarder gives up on it.
	/// </summary>
	/// <value>A positive duration; 100 seconds by default.</value>
	/// <remarks>
	/// A request that accepts <c>text/event-stream</c> is exempt: such a stream stays open while nothing happens, and ends
	/// when either side closes it or when the sign-in ends.
	/// </remarks>
	public TimeSpan ForwarderActivityTimeout { get; set; } = TimeSpan.FromSeconds(100);

	/// <summary>
	/// Gets or sets how long the server waits for the identity provider when it needs an access token of a user.
	/// </summary>
	/// <value>A positive duration; 30 seconds by default.</value>
	/// <remarks>
	/// It covers waiting for the refresh of another call of the same sign-in as well as the answer of the identity provider. When it
	/// elapses the forwarder answers <c>503 Service Unavailable</c> and a client of an API in the application fails with an
	/// <see cref="HttpRequestException"/> carrying that status code.
	/// </remarks>
	public TimeSpan TokenRequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Gets the request headers a forwarded call carries besides the ones every API call needs.
	/// </summary>
	/// <value>Header names, compared without regard to case; none by default.</value>
	/// <remarks>
	/// <para>
	/// Without an entry here, the forwarder passes on these headers of the browser's request and no others:
	/// <c>Content-Type</c>, <c>Content-Length</c>, <c>Content-Encoding</c>, <c>Content-Language</c>, <c>Accept</c>,
	/// <c>Accept-Encoding</c>, <c>Accept-Language</c>, <c>If-Match</c>, <c>If-None-Match</c>, <c>If-Modified-Since</c>,
	/// <c>If-Unmodified-Since</c>, <c>If-Range</c>, <c>Range</c>, <c>Cache-Control</c>, <c>Pragma</c>,
	/// <c>Last-Event-ID</c>, <c>traceparent</c> and <c>tracestate</c>. The user's credential is added by the forwarder.
	/// </para>
	/// <para>
	/// When the browser sends no trace context, the tracing of the host writes its own. <c>baggage</c> is left out, the
	/// browser's header as well as what the host's current activity carries, unless <c>baggage</c> is listed here.
	/// </para>
	/// <para>
	/// A header added here goes to every registered API as the browser sent it. Any script of a page can set it, so an API
	/// must not take it as proof of anything.
	/// </para>
	/// <para>
	/// <c>Cookie</c>, <c>Authorization</c>, <c>Proxy-Authorization</c>, <c>X-API-Key</c>, <c>Forwarded</c>, <c>Host</c>, the
	/// anti-forgery header and the <c>X-Forwarded-</c> and <c>X-Original-</c> headers can never be added: the host does not
	/// start with one of them.
	/// </para>
	/// <para>
	/// In the Server render mode the application calls the APIs itself, not through the forwarder, so this list has no part
	/// in it. A header that a client of an API adds there has to be listed here to reach the API from the browser.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// builder.Services.Configure&lt;UiShellServerOptions&gt;(o => o.ForwarderAdditionalRequestHeaders.Add("X-Tenant-Id"));
	/// </code>
	/// </example>
	public ISet<string> ForwarderAdditionalRequestHeaders { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
